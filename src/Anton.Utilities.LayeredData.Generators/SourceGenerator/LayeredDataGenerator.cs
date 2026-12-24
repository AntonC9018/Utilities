using System.Collections.Immutable;
using Anton.Utilities.LayeredData.Generators.Analysis;
using Anton.Utilities.LayeredData.Generators.Emission;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators;

internal sealed record GeneratedFile(string Name, string Text);

internal sealed record GeneratorOutput(
    EquatableArray<GeneratedFile> Files,
    EquatableArray<DiagnosticInfo> Diagnostics)
{
    public static readonly GeneratorOutput Empty = new(
        Files: ImmutableArray<GeneratedFile>.Empty,
        Diagnostics: ImmutableArray<DiagnosticInfo>.Empty);
}

/// <summary>
/// Looks at the whole project at once, because how a property merges depends on types declared
/// anywhere in it. Only text leaves the analysis, so unchanged output isn't compiled again.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class LayeredDataGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var output = context.CompilationProvider.Select(Generate);

        // Locations change with every edit, so they are kept apart from the files.
        var diagnostics = output.Select(static (x, _) => x.Diagnostics);
        context.RegisterSourceOutput(diagnostics, static (productionContext, diagnostics) =>
        {
            foreach (var diagnostic in diagnostics)
            {
                productionContext.ReportDiagnostic(diagnostic.ToDiagnostic());
            }
        });

        var files = output.Select(static (x, _) => x.Files);
        context.RegisterSourceOutput(files, static (productionContext, files) =>
        {
            foreach (var file in files)
            {
                productionContext.AddSource(hintName: file.Name, source: file.Text);
            }
        });
    }

    private static GeneratorOutput Generate(Compilation compilation, CancellationToken cancellationToken)
    {
        var marker = compilation.GetTypeByMetadataName(LayeredDataNames.LayeredData);
        bool usesLayeredData = marker is not null && !marker.ContainingAssembly.Is(compilation.Assembly);
        if (!usesLayeredData)
        {
            return GeneratorOutput.Empty;
        }

        var analyzer = new ModuleAnalyzer(compilation: compilation, cancellationToken: cancellationToken);
        if (analyzer.Analyze() is not { } module)
        {
            return GeneratorOutput.Empty;
        }

        var files = new ModuleEmitter(module).Emit();
        return new(Files: files, Diagnostics: module.Diagnostics);
    }
}
