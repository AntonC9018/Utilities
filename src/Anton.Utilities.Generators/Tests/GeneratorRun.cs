using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.Generators.Tests;

/// <summary>What came out of running the generators over one source file.</summary>
internal sealed record GeneratorRun(
    ImmutableArray<Diagnostic> Diagnostics,
    ImmutableArray<Diagnostic> CompilationErrors,
    ImmutableArray<GeneratedSourceResult> Files)
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.ComponentModel.DataAnnotations;
        using System.Linq;
        using System.Text.Json.Serialization;
        using Anton.Utilities.BasicOperations;
        using Anton.Utilities.Building;
        using Anton.Utilities.Layers;
        using Anton.Utilities.Wrappers;
        using KeyAttribute = Anton.Utilities.BasicOperations.KeyAttribute;

        """;

    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly ImmutableArray<MetadataReference> References = LoadReferences();

    public static GeneratorRun Of(string source, string assemblyName = "Company.Tests")
    {
        var compilation = Compile(source: source, assemblyName: assemblyName);
        return Of(compilation);
    }

    /// <summary>Runs over a project that references only these packages. The source has no usings.</summary>
    public static GeneratorRun OfPackages(string source, IReadOnlyCollection<string> packages)
    {
        var references = References
            .Where(x => !IsOtherPackage(reference: x, packages: packages))
            .ToArray();
        var tree = CSharpSyntaxTree.ParseText(text: source, options: ParseOptions);
        var compilation = Compile("")
            .RemoveAllSyntaxTrees()
            .AddSyntaxTrees(tree)
            .WithReferences(references);
        return Of(compilation);
    }

    private static bool IsOtherPackage(MetadataReference reference, IEnumerable<string> packages)
    {
        string name = Path.GetFileNameWithoutExtension(reference.Display!);
        if (!name.StartsWith(value: "Anton.Utilities.", comparisonType: StringComparison.Ordinal))
        {
            return false;
        }

        bool isListed = packages.Any(x => name == $"Anton.Utilities.{x}");
        if (isListed)
        {
            return false;
        }
        return true;
    }

    /// <summary>Runs over a project that references another one, which has generated code too.</summary>
    public static GeneratorRun OfReferencing(string dependency, string source)
    {
        var compiled = Compile(source: dependency, assemblyName: "Company.Shared");
        _ = CreateDriver()
            .RunGeneratorsAndUpdateCompilation(
                compilation: compiled,
                outputCompilation: out var updated,
                diagnostics: out _);
        using var image = new MemoryStream();
        var result = updated.Emit(image);
        Assert.Empty(result.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error));

        image.Position = 0;
        var reference = MetadataReference.CreateFromStream(image);
        var compilation = Compile(source)
            .AddReferences(reference);
        return Of(compilation);
    }

    private static GeneratorRun Of(CSharpCompilation compilation)
    {
        var driver = CreateDriver()
            .RunGeneratorsAndUpdateCompilation(
                compilation: compilation,
                outputCompilation: out var updated,
                diagnostics: out var diagnostics);
        var errors = updated.GetDiagnostics()
            .Where(x => x.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        var files = driver.GetRunResult()
            .Results[0]
            .GeneratedSources;
        return new(
            Diagnostics: diagnostics,
            CompilationErrors: errors,
            Files: files);
    }

    public static CSharpCompilation Compile(string source, string assemblyName = "Company.Tests")
    {
        var tree = CSharpSyntaxTree.ParseText(text: $"{Usings}{source}", options: ParseOptions);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable);
        return CSharpCompilation.Create(
            assemblyName: assemblyName,
            syntaxTrees: [tree],
            references: References,
            options: options);
    }

    public static GeneratorDriver CreateDriver()
    {
        var driverOptions = new GeneratorDriverOptions(
            disabledOutputs: IncrementalGeneratorOutputKind.None,
            trackIncrementalGeneratorSteps: true);
        return CSharpGeneratorDriver.Create(
            generators: [new UtilitiesGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            driverOptions: driverOptions);
    }

    public string TextOf(string file)
    {
        return Files.Single(x => x.HintName == $"{file}.g.cs")
            .SourceText
            .ToString();
    }

    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        string assemblies = (string) AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return assemblies.Split(Path.PathSeparator)
            .Select(x => (MetadataReference) MetadataReference.CreateFromFile(x))
            .ToImmutableArray();
    }
}
