using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.LayeredData.Generators.Tests;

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
        using Anton.Utilities.LayeredData;
        using Anton.Utilities.Wrappers;
        using KeyAttribute = Anton.Utilities.LayeredData.KeyAttribute;

        """;

    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly ImmutableArray<MetadataReference> References = LoadReferences();

    public static GeneratorRun Of(string source, string assemblyName = "Company.Tests")
    {
        var compilation = Compile(source: source, assemblyName: assemblyName);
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
            generators: [new LayeredDataGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            driverOptions: driverOptions);
    }

    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        string assemblies = (string) AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return assemblies.Split(Path.PathSeparator)
            .Select(x => (MetadataReference) MetadataReference.CreateFromFile(x))
            .ToImmutableArray();
    }
}
