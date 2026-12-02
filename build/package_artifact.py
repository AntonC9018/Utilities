"""Smoke-test the release nupkgs in a clean consumer, then record their bytes and CI provenance."""

import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile

REPOSITORY_FULL_NAME = "AntonC9018/Utilities"
PROPS_PATH = "Directory.Build.props"
PACKAGES = (
    ("Anton.Utilities", "src/Anton.Utilities/Anton.Utilities.csproj"),
    ("Anton.Utilities.Parsing", "src/Anton.Utilities.Parsing/Anton.Utilities.Parsing.csproj"),
    ("Anton.Utilities.DependencyInjection", "src/Anton.Utilities.DependencyInjection/Anton.Utilities.DependencyInjection.csproj"),
)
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


def package_metadata(path, expected_package_id):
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
        dependencies = {
            dep.get("id"): dep.get("version")
            for dep in metadata.findall(".//n:dependency", ns)
            if dep.get("id")
        }
        entry_names = set(entries)
        required = {f"lib/net10.0/{expected_package_id}.dll", "README.md"}
        require(required <= entry_names, f"Missing required package files in {path.name}: {required - entry_names}")
    require(package_id == expected_package_id, f"Unexpected package identity: {package_id}")
    require("Anton.CodingRules" not in dependencies, f"{expected_package_id} must not export Anton.CodingRules")
    if expected_package_id == "Anton.Utilities":
        require(not dependencies, f"Anton.Utilities must have zero NuGet dependencies, found: {dependencies}")
    elif expected_package_id == "Anton.Utilities.Parsing":
        require(set(dependencies) == {"Anton.Utilities"}, f"Unexpected dependencies for Parsing: {dependencies}")
    elif expected_package_id == "Anton.Utilities.DependencyInjection":
        require(
            set(dependencies) == {"Microsoft.Extensions.DependencyInjection"},
            f"Unexpected dependencies for DependencyInjection: {dependencies}",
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

        csproj = f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Anton.Utilities" Version="{versions_by_id['Anton.Utilities']}" />
    <PackageReference Include="Anton.Utilities.Parsing" Version="{versions_by_id['Anton.Utilities.Parsing']}" />
    <PackageReference Include="Anton.Utilities.DependencyInjection" Version="{versions_by_id['Anton.Utilities.DependencyInjection']}" />
  </ItemGroup>
</Project>
"""
        (consumer / "Consumer.csproj").write_text(csproj, encoding="utf-8")

        program = """using System.Text;
using System.Text.Json;
using Anton.Utilities;
using Anton.Utilities.DependencyInjection;
using Anton.Utilities.DependencyInjection.ScopePlans;
using Anton.Utilities.Json;
using Anton.Utilities.Parsing;
using Microsoft.Extensions.DependencyInjection;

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

var graph = provider.GetRequiredService<ScopePlanGraph>();
if (graph is null)
{
    throw new InvalidOperationException("ScopePlan check failed.");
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

    actual_packages = sorted(directory.glob("*.nupkg"))
    actual_names = {p.name for p in actual_packages}
    require(
        actual_names == set(expected_files.values()),
        f"Expected nupkgs {sorted(expected_files.values())}, found {sorted(actual_names)}",
    )

    commit = os.environ.get("GITHUB_SHA")
    if not commit:
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()

    packages_by_id = {}
    manifest_packages = []
    for package_id, _ in PACKAGES:
        package = directory / expected_files[package_id]
        version, repository_commit = package_metadata(package, package_id)
        require(version == expected_versions[package_id], f"Package version differs from source for {package_id}")
        require(repository_commit == commit, f"Package repository commit differs from tested source for {package_id}")
        packages_by_id[package_id] = package
        digest = hashlib.sha256(package.read_bytes()).hexdigest()
        manifest_packages.append({
            "package_id": package_id,
            "version": version,
            "file": package.name,
            "sha256": digest,
        })

    smoke_test(packages_by_id, expected_versions)

    manifest = {
        "schema": 1,
        "repository": os.environ.get("GITHUB_REPOSITORY", REPOSITORY_FULL_NAME),
        "commit": commit,
        "run_id": int(os.environ.get("GITHUB_RUN_ID", "0")),
        "run_attempt": int(os.environ.get("GITHUB_RUN_ATTEMPT", "1")),
        "release_version": release_version,
        "packages": manifest_packages,
    }
    (directory / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    summary = ", ".join(f"{p['file']} ({p['sha256'][:12]})" for p in manifest_packages)
    print(f"Tested {summary} at {commit}")


if __name__ == "__main__":
    main()
