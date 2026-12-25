"""Check the release nupkgs and smoke-test them in a clean consumer.

Then write release.txt: the tag that releases them, and the name of every package.
CI signs it with the packages, and the release workflow publishes exactly what it lists.
"""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile

PROPS_PATH = "Directory.Build.props"
RELEASE_FILE = "release.txt"
PACKAGES = (
    ("Anton.Utilities", "src/Anton.Utilities/Anton.Utilities.csproj"),
    ("Anton.Utilities.Parsing", "src/Anton.Utilities.Parsing/Anton.Utilities.Parsing.csproj"),
    ("Anton.Utilities.DependencyInjection.Helpers", "src/Anton.Utilities.DependencyInjection.Helpers/Anton.Utilities.DependencyInjection.Helpers.csproj"),
    ("Anton.Utilities.DependencyInjection.ScopePlans", "src/Anton.Utilities.DependencyInjection.ScopePlans/Anton.Utilities.DependencyInjection.ScopePlans.csproj"),
    ("Anton.Utilities.DependencyInjection.CommandDotNet", "src/Anton.Utilities.DependencyInjection.CommandDotNet/Anton.Utilities.DependencyInjection.CommandDotNet.csproj"),
    ("Anton.Utilities.Trees", "src/Anton.Utilities.Trees/Anton.Utilities.Trees.csproj"),
    ("Anton.Utilities.BasicOperations", "src/Anton.Utilities.BasicOperations/Anton.Utilities.BasicOperations.csproj"),
    ("Anton.Utilities.Building", "src/Anton.Utilities.Building/Anton.Utilities.Building.csproj"),
    ("Anton.Utilities.Layers", "src/Anton.Utilities.Layers/Anton.Utilities.Layers.csproj"),
    ("Anton.Utilities.Layers.Json", "src/Anton.Utilities.Layers.Json/Anton.Utilities.Layers.Json.csproj"),
    ("Anton.Utilities.ScopedConfigs", "src/Anton.Utilities.ScopedConfigs/Anton.Utilities.ScopedConfigs.csproj"),
    ("Anton.Utilities.Generators", "src/Anton.Utilities.Generators/SourceGenerator/Generators.SourceGenerator.csproj"),
    ("Anton.Utilities.RichText", "src/Anton.Utilities.RichText/Anton.Utilities.RichText.csproj"),
    ("Anton.Utilities.RichText.Html", "src/Anton.Utilities.RichText.Html/Anton.Utilities.RichText.Html.csproj"),
    ("Anton.Utilities.RichText.Html.Moodle", "src/Anton.Utilities.RichText.Html.Moodle/Anton.Utilities.RichText.Html.Moodle.csproj"),
    ("Anton.Utilities.RichText.Markdown", "src/Anton.Utilities.RichText.Markdown/Anton.Utilities.RichText.Markdown.csproj"),
    ("Anton.Utilities.RichText.Docx", "src/Anton.Utilities.RichText.Docx/Anton.Utilities.RichText.Docx.csproj"),
    ("Anton.Utilities.Wrappers", "src/Anton.Utilities.Wrappers/SourceGenerator/Wrappers.SourceGenerator.csproj"),
)
WRAPPERS_PACKAGE_ID = "Anton.Utilities.Wrappers"
GENERATORS_PACKAGE_ID = "Anton.Utilities.Generators"
ANALYZER_PACKAGE_IDS = frozenset({WRAPPERS_PACKAGE_ID, GENERATORS_PACKAGE_ID})
# Whoever installs any of these gets the generator too, so each one has to pass it on.
GENERATOR_CARRIERS = {
    "Anton.Utilities.BasicOperations": GENERATORS_PACKAGE_ID,
    "Anton.Utilities.Building": GENERATORS_PACKAGE_ID,
    "Anton.Utilities.Layers": "Anton.Utilities.BasicOperations",
    "Anton.Utilities.Layers.Json": "Anton.Utilities.Layers",
    "Anton.Utilities.ScopedConfigs": "Anton.Utilities.Layers",
}
EXPECTED_DEPENDENCIES = {
    "Anton.Utilities": frozenset(),
    "Anton.Utilities.Parsing": frozenset({"Anton.Utilities"}),
    "Anton.Utilities.DependencyInjection.Helpers": frozenset({"Microsoft.Extensions.DependencyInjection.Abstractions"}),
    "Anton.Utilities.DependencyInjection.ScopePlans": frozenset({"Anton.Utilities.DependencyInjection.Helpers", "Microsoft.Extensions.DependencyInjection.Abstractions"}),
    "Anton.Utilities.DependencyInjection.CommandDotNet": frozenset({"Anton.Utilities.DependencyInjection.ScopePlans", "CommandDotNet", "Microsoft.Extensions.DependencyInjection"}),
    "Anton.Utilities.Trees": frozenset({"Anton.Utilities"}),
    "Anton.Utilities.BasicOperations": frozenset({"Anton.Utilities", "Anton.Utilities.Generators"}),
    "Anton.Utilities.Building": frozenset({"Anton.Utilities.Generators"}),
    "Anton.Utilities.Layers": frozenset({"Anton.Utilities.BasicOperations", "Anton.Utilities.Trees"}),
    "Anton.Utilities.Layers.Json": frozenset({"Anton.Utilities.Layers", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Options"}),
    "Anton.Utilities.ScopedConfigs": frozenset({"Anton.Utilities.Layers", "Microsoft.Extensions.DependencyInjection.Abstractions"}),
    "Anton.Utilities.Generators": frozenset(),
    "Anton.Utilities.RichText": frozenset({"Anton.Utilities"}),
    "Anton.Utilities.RichText.Html": frozenset({"Anton.Utilities.RichText"}),
    "Anton.Utilities.RichText.Html.Moodle": frozenset({"Anton.Utilities.RichText.Html"}),
    "Anton.Utilities.RichText.Markdown": frozenset({"Anton.Utilities.RichText"}),
    "Anton.Utilities.RichText.Docx": frozenset({"Anton.Utilities.RichText"}),
    "Anton.Utilities.Wrappers": frozenset(),
}
SCRIPT_PATH = Path(__file__)
RESOLVED_SCRIPT_PATH = SCRIPT_PATH.resolve()
ROOT = RESOLVED_SCRIPT_PATH.parent.parent


def require(condition, message):
    if not condition:
        raise ValueError(message)


def source_release_version(props_xml):
    project = ET.fromstring(props_xml)
    versions = project.findall("./PropertyGroup/VersionPrefix")
    require(len(versions) == 1 and versions[0].text, "Expected one explicit VersionPrefix in Directory.Build.props")
    return versions[0].text.strip()


def source_package_version(props_xml, project_xml):
    prefix = source_release_version(props_xml)
    project = ET.fromstring(project_xml)
    explicit_versions = project.findall("./PropertyGroup/Version")
    require(len(explicit_versions) == 0, "Use VersionPrefix in Directory.Build.props and optional VersionSuffix per package")
    suffixes = project.findall("./PropertyGroup/VersionSuffix")
    require(len(suffixes) <= 1, "Expected at most one VersionSuffix per package")
    if suffixes and suffixes[0].text and suffixes[0].text.strip():
        return f"{prefix}-{suffixes[0].text.strip()}"
    return prefix


def required_package_files(package_id):
    if package_id == WRAPPERS_PACKAGE_ID:
        return {
            "analyzers/dotnet/cs/Wrappers.SourceGenerator.dll",
            "analyzers/dotnet/cs/Wrappers.Shared.dll",
            "lib/netstandard2.0/Wrappers.Shared.dll",
            "README.md",
        }
    if package_id == GENERATORS_PACKAGE_ID:
        return {
            "analyzers/dotnet/cs/Generators.SourceGenerator.dll",
            "analyzers/dotnet/cs/Generators.Shared.dll",
            "analyzers/dotnet/cs/Anton.SourceGeneration.dll",
            "README.md",
        }
    return {f"lib/net10.0/{package_id}.dll", "README.md"}


def passes_on_analyzers(dependency):
    """Says whether whoever installs the package also gets the analyzers of the dependency."""
    include = dependency.get("include") or "All"
    exclude = dependency.get("exclude") or ""
    included = {part.strip().lower() for part in include.split(",")}
    excluded = {part.strip().lower() for part in exclude.split(",")}
    return bool(included & {"all", "analyzers"}) and not excluded & {"all", "analyzers"}


def package_metadata(path, expected_package_id, expected_versions=None):
    with ZipFile(path) as package:
        entries = package.namelist()
        specs = [name for name in entries if name.endswith(".nuspec")]
        require(len(specs) == 1, "Expected exactly one nuspec")
        spec = ET.fromstring(package.read(specs[0]))
        namespace = spec.tag.split("}")[0].lstrip("{")
        ns = {"n": namespace}
        metadata = spec.find("n:metadata", ns)
        require(metadata is not None, "Missing nuspec metadata")
        package_id = metadata.findtext("n:id", namespaces=ns)
        version = metadata.findtext("n:version", namespaces=ns)
        repository = metadata.find("n:repository", ns)
        commit = repository.get("commit") if repository is not None else None
        dependency_elements = {
            dep.get("id"): dep
            for dep in metadata.findall(".//n:dependency", ns)
            if dep.get("id")
        }
        dependencies = {dep_id: dep.get("version") for dep_id, dep in dependency_elements.items()}
        entry_names = set(entries)
        required = required_package_files(expected_package_id)
        require(required <= entry_names, f"Missing required package files in {path.name}: {required - entry_names}")
        if expected_package_id in ANALYZER_PACKAGE_IDS:
            require(
                not any(name.startswith("lib/net10.0/") for name in entry_names),
                f"{expected_package_id} must not contain lib/net10.0/ assemblies",
            )
    require(package_id == expected_package_id, f"Unexpected package identity: {package_id}")
    require("Anton.CodingRules" not in dependencies, f"{expected_package_id} must not export Anton.CodingRules")
    expected_deps = EXPECTED_DEPENDENCIES[expected_package_id]
    require(
        set(dependencies) == expected_deps,
        f"Unexpected dependencies for {expected_package_id}: expected {sorted(expected_deps)}, found {dependencies}",
    )
    carrier = GENERATOR_CARRIERS.get(expected_package_id)
    if carrier is not None:
        require(
            passes_on_analyzers(dependency_elements[carrier]),
            f"{expected_package_id} must pass on the generator that comes with {carrier}",
        )
    if expected_versions is not None:
        for dep_id, dep_version in dependencies.items():
            if dep_id in expected_versions:
                require(
                    dep_version == expected_versions[dep_id],
                    f"Unexpected {dep_id} dependency version in {expected_package_id}: "
                    f"expected {expected_versions[dep_id]}, found {dep_version}",
                )
    return version, commit


def smoke_test(packages_by_id, versions_by_id):
    with tempfile.TemporaryDirectory(prefix="utilities-package-") as directory:
        consumer = Path(directory)
        feed = consumer / "feed"
        feed.mkdir()
        for package in packages_by_id.values():
            shutil.copy2(package, feed)
        shutil.copy2(ROOT / "global.json", consumer)

        package_references = "\n".join(
            f'    <PackageReference Include="{package_id}" Version="{versions_by_id[package_id]}" />'
            for package_id, _ in PACKAGES
            # Nobody installs it, the other packages bring it along.
            if package_id != GENERATORS_PACKAGE_ID
        )
        csproj = f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
{package_references}
  </ItemGroup>
</Project>
"""
        (consumer / "Consumer.csproj").write_text(csproj, encoding="utf-8")

        program = """using System.Text;
using System.Text.Json;
using Anton.Utilities;
using Anton.Utilities.BasicOperations;
using Anton.Utilities.Building;
using Anton.Utilities.DependencyInjection.CommandDotNet;
using Anton.Utilities.DependencyInjection.Helpers;
using Anton.Utilities.DependencyInjection.ScopePlans;
using Anton.Utilities.Json;
using Anton.Utilities.Layers;
using Anton.Utilities.Layers.Json;
using Anton.Utilities.Parsing;
using Anton.Utilities.RichText;
using Anton.Utilities.RichText.Docx;
using Anton.Utilities.RichText.Html;
using Anton.Utilities.RichText.Html.Moodle;
using Anton.Utilities.RichText.Markdown;
using Anton.Utilities.ScopedConfigs;
using Anton.Utilities.Trees;
using Anton.Utilities.Wrappers;
using CommandDotNet;
using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.RichText.RichTextFactory;

var bits = EnumBitArray.Create<SampleKind>([SampleKind.First]);
if (!bits.IsSet(SampleKind.First) || bits.IsSet(SampleKind.Second))
{
    throw new InvalidOperationException("EnumBitArray check failed.");
}

var labels = OneForEach.Enum<SampleKind>().Builder<string>()
    .Set(SampleKind.First, "one")
    .Set(SampleKind.Second, "two")
    .Build();
var sb = new StringBuilder();
var listBuilder = new ListStringBuilder(sb, ",");
foreach (var (key, value) in labels)
{
    listBuilder.Append($"{key}={value}");
}

var jsonOptions = new JsonSerializerOptions();
jsonOptions.Converters.Add(new SingleValueWrapperConverterFactory());
var serialized = JsonSerializer.Serialize(new Wrapper(42), jsonOptions);
if (serialized != "42")
{
    throw new InvalidOperationException($"Unexpected JSON: {serialized}");
}

var reader = new SequenceReader("abc123");
reader.Move(3);
var span = "abcdef".AsSpan();
var offset = LexerHelper.FindOffset(span[4..], span[1..]);
if (reader.PeekSpanUntilEnd().ToString() != "123" || offset != 3)
{
    throw new InvalidOperationException("Parsing check failed.");
}

var services = new ServiceCollection();
services.Register<DemoService>(ServiceLifetime.Singleton).AsService(ServiceType.Create<IDemoService>());
services.AddScopePlans();
using var provider = services.BuildServiceProvider();
if (provider.GetRequiredService<IDemoService>() is null)
{
    throw new InvalidOperationException("DI registration check failed.");
}

var plan = provider.GetRequiredService<ScopePlan<DemoService>>().Plan;
if (plan.Errors.Length > 0)
{
    throw new InvalidOperationException("ScopePlan check failed.");
}

var commandServices = new ServiceCollection();
commandServices.AddScopePlans();
commandServices.AddSingleton(new GreetingSettings("Hello"));
commandServices.AddScoped<Greeted>();
commandServices.AddSeed<Person>();
commandServices.AddArguments<PersonArguments, Person>(a => new Person(a.Name));
commandServices.AddCommand<GreetingCommands>();
if (commandServices.FindPlanErrors() is [var planError, ..])
{
    throw new InvalidOperationException($"Command plan check failed: {planError}");
}
var runner = new AppRunner<GreetingCommands>();
await using (runner.UseServices(commandServices))
{
    int exitCode = await runner.RunAsync("Greet", "--Name", "packages");
    if (exitCode != 0 || GreetingCommands.LastGreeting != "Hello, packages")
    {
        throw new InvalidOperationException($"Command check failed: {exitCode}, {GreetingCommands.LastGreeting}");
    }
}

var richText = Create($"See {Bold("docs")} and {Code("a_b")}\\n");
var html = richText.ToHtmlString();
if (html != "See <b>docs</b> and <code>a_b</code>\\n")
{
    throw new InvalidOperationException($"Unexpected HTML: {html}");
}

var moodleHtml = Create($"Pick {Code("a b")}.").ToMoodleHtmlString();
if (moodleHtml != "Pick <code>a&#160;b</code>.")
{
    throw new InvalidOperationException($"Unexpected Moodle HTML: {moodleHtml}");
}

var markdown = richText.ToMarkdownString();
if (markdown != "See **docs** and `a_b`\\n")
{
    throw new InvalidOperationException($"Unexpected Markdown: {markdown}");
}

var docx = richText.ToDocxRunsXml();
if (!docx.Contains("<w:b />", StringComparison.Ordinal)
    || !docx.Contains("<w:rStyle w:val=\\"InlineCodeChar\\" />", StringComparison.Ordinal)
    || !docx.Contains("<w:br />", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Unexpected DOCX XML: {docx}");
}

var sampleId = new SampleId(17);
int rawId = (int) sampleId;
var roundTrippedId = (SampleId) rawId;
OptionalX missing = OptionalX.Null;
OptionalX present = sampleId;
if (sampleId.ToString() != "17"
    || roundTrippedId != sampleId
    || missing.HasValue
    || missing.ToString() != ""
    || !present.HasValue
    || present.ToString() != "17"
    || (SampleId) present != sampleId
    || present.ValueOrThrow != sampleId
    || !present.TryGetValue(out var unpackedId)
    || unpackedId != sampleId)
{
    throw new InvalidOperationException("Wrappers check failed.");
}

var layeredServices = new ServiceCollection();
layeredServices.AddConsumerLayeredData();
layeredServices.AddSingleton<IMarkerDataHelper, CourseHelper>();
using var layeredProvider = layeredServices.BuildServiceProvider(validateScopes: true);
var tree = layeredProvider.GetRequiredService<TreeBuilder>();
tree.Defaults.Builder<CalendarConfig>().Value().Reminders.Add(new() { Channel = "mail", Minutes = 5 });
var course = tree.AddNode(new Layer("Course"));
course.Builder<CalendarConfig>().Value().Threshold = sampleId;
using var layeredScope = layeredProvider.CreateScope();
var calendar = layeredScope.ServiceProvider.GetRequiredService<DataProvider<BuiltCalendarConfig>>().Get();
if (calendar is not { Name: "Lessons", Threshold.Value: 17, Reminders: [{ Minutes: 5 }] })
{
    throw new InvalidOperationException("Scoped configs check failed.");
}

var stack = new LayerStack();
var history = new LayerHistory();
stack.Add(new("Defaults")).Builder<CalendarConfig>().Value().Name = "From the defaults";
stack.Add(new("Flags")).Builder<CalendarConfig>().Edit(edit =>
{
    edit.Name = "From the flags";
    edit.Threshold = sampleId;
});
var combined = stack.ConstructValue<CalendarConfig>(notes: history)!;
if (combined.Build().Name != "From the flags" || history.Count != 3)
{
    throw new InvalidOperationException("Layers check failed.");
}

var saved = new MemoryStream();
await new LayerSerializer([ConsumerLayeredData.Json]).SerializeValues(stack, saved);
var savedJson = Encoding.UTF8.GetString(saved.ToArray());
if (!savedJson.Contains("From the defaults", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Unexpected layers JSON: {savedJson}");
}

Console.WriteLine($"OK:{sb}");

enum SampleKind
{
    First,
    Second,
}

readonly record struct Wrapper(int Value);

interface IDemoService;
sealed class DemoService : IDemoService;

sealed record GreetingSettings(string Greeting);
sealed record Person(string Name);
sealed class Greeted;

sealed class GreetingHandler(GreetingSettings settings, Person person)
{
    public string Greeting => $"{settings.Greeting}, {person.Name}";
}

public sealed class PersonArguments : IArgumentModel
{
    [Option]
    public string Name { get; set; } = "";
}

sealed class GreetingCommands(ScopeForkFactory<GreetingHandler> handlers, Greeted greeted, CancellationToken cancellation)
{
    public static string? LastGreeting { get; private set; }

    public async Task Greet(PersonArguments person)
    {
        _ = (person, greeted);
        await using var scope = await handlers.OpenAsync(cancellation);
        LastGreeting = scope.Handler.Greeting;
    }
}

[LayeredData]
public sealed partial class CalendarConfig
{
    [Default("Lessons")] public string? Name { get; set; }
    public OptionalX Threshold { get; set; }
    public List<Reminder> Reminders { get; set; } = [];
}

public sealed class Reminder
{
    [Key] public required string Channel { get; init; }
    public int? Minutes { get; set; }
}

[LayeredData]
public sealed partial class CourseMarker;

sealed class CourseHelper(TreeBuilder tree) : MarkerDataHelperBase<CourseMarker>
{
    public override CourseMarker GetMarkerData(IServiceProvider sp) => new();
    public override NodePath<MutableNode>? GetCurrentPath(CourseMarker marker) => new([tree.BaseNode, tree.BaseNode.ChildNodes[0]]);
}

[Wrapper(OptionalType = typeof(OptionalX))]
public readonly partial record struct SampleId(int Value);

public readonly partial record struct OptionalX;
"""
        (consumer / "Program.cs").write_text(program, encoding="utf-8")

        config = ET.Element("configuration")
        sources = ET.SubElement(config, "packageSources")
        ET.SubElement(sources, "clear")
        ET.SubElement(sources, "add", key="tested-packages", value=str(feed))
        ET.SubElement(sources, "add", key="nuget.org", value="https://api.nuget.org/v3/index.json")
        ET.ElementTree(config).write(consumer / "NuGet.Config", encoding="utf-8")

        env = dict(os.environ, NUGET_PACKAGES=str(consumer / "packages"))
        result = subprocess.run(
            ["dotnet", "run", "--project", "Consumer.csproj", "-c", "Release"],
            cwd=consumer,
            env=env,
            text=True,
            capture_output=True,
        )
        require(result.returncode == 0, f"Clean consumer failed:\n{result.stdout}\n{result.stderr}")
        require("OK:First=one,Second=two" in result.stdout, f"Unexpected consumer output: {result.stdout}")


def main():
    directory = Path(sys.argv[1]).resolve()
    props_xml = (ROOT / PROPS_PATH).read_text(encoding="utf-8")
    release_version = source_release_version(props_xml)

    expected_versions = {}
    expected_files = {}
    for package_id, csproj_rel in PACKAGES:
        project_xml = (ROOT / csproj_rel).read_text(encoding="utf-8")
        version = source_package_version(props_xml, project_xml)
        expected_versions[package_id] = version
        expected_files[package_id] = f"{package_id}.{version}.nupkg"

    expected_names = sorted(expected_files.values())
    actual_names = sorted(path.name for path in directory.iterdir() if path.name != RELEASE_FILE)
    require(actual_names == expected_names, f"Expected only {expected_names}, found {actual_names}")

    commit = os.environ.get("GITHUB_SHA")
    if not commit:
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()

    packages_by_id = {}
    for package_id, _ in PACKAGES:
        package = directory / expected_files[package_id]
        version, repository_commit = package_metadata(package, package_id, expected_versions=expected_versions)
        require(version == expected_versions[package_id], f"Package version differs from source for {package_id}")
        require(repository_commit == commit, f"Package repository commit differs from tested source for {package_id}")
        packages_by_id[package_id] = package

    smoke_test(packages_by_id, expected_versions)

    release_lines = [f"v{release_version}", *expected_names]
    (directory / RELEASE_FILE).write_text("\n".join(release_lines) + "\n", encoding="utf-8")
    print(f"Tested {', '.join(expected_names)} at {commit}")


if __name__ == "__main__":
    main()
