using System.Collections.Immutable;
using System.Reflection;
using Anton.Utilities.Wrappers.SourceGenerator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.Wrappers.SourceGenerator.Tests;

public sealed class WrapperGeneratorTests
{
    [Theory]
    [InlineData("public readonly partial record struct TextValue(string Value);", "Value ?? string.Empty")]
    [InlineData("public readonly partial record struct NumberValue(int Value);", "ISpanFormattable")]
    [InlineData("public readonly partial record struct LegacyWrapper(Legacy Value);", "IFormattable")]
    public void Emits_wrapper_members(string declaration, string expected)
    {
        var output = Run($"{AttributeSource}\n{LegacyType}\n[Wrapper]\n{declaration}");

        Assert.Contains(expectedSubstring: expected, actualString: output.Source);
        Assert.Contains(expectedSubstring: "explicit operator", actualString: output.Source);
        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Fact]
    public void Emits_default_sentinel_optional_wrapper()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(OptionalLanguage))] public readonly partial record struct Language(ushort Value); public readonly partial record struct OptionalLanguage;");

        Assert.Contains(
            expectedSubstring: "EqualityComparer<ushort>.Default.Equals(Value, default(ushort))",
            actualString: output.Source);
        Assert.Contains(expectedSubstring: "public static global::OptionalLanguage Null", actualString: output.Source);
        Assert.Contains(expectedSubstring: "TryGetValue", actualString: output.Source);
        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Fact]
    public void Emits_custom_sentinel_optional_wrapper()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(OptionalPositive), NullSentinelMember = nameof(NullSentinel))] public readonly partial record struct Positive(int Value) {{ internal const int NullSentinel = -1; }} public readonly partial record struct OptionalPositive;");

        Assert.Contains(expectedSubstring: "Value, global::Positive.NullSentinel", actualString: output.Source);
        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Theory]
    [InlineData("[Wrapper] public record struct Bad(int Value);", "AUW0001")]
    [InlineData("[Wrapper] public readonly partial record struct Bad(int First, int Second);", "AUW0001")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad))] public readonly partial record struct Good(int Value); public readonly partial record struct OptionalBad { public int HasValue { get; } }", "AUW0002")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value); public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value) { internal const string Missing = \"x\"; } public readonly partial record struct OptionalBad;", "AUW0003")]
    public void Reports_invalid_declarations(string declarations, string diagnosticId)
    {
        var output = Run($"{AttributeSource}\n{declarations}");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == diagnosticId);
    }

    private static GeneratedOutput Run(string source)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var syntaxTrees = ImmutableArray.Create(CSharpSyntaxTree.ParseText(source, parseOptions));
        var references = GetReferences();
        var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable)
            .WithGeneralDiagnosticOption(ReportDiagnostic.Error);
        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: syntaxTrees,
            references: references,
            options: compilationOptions);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new WrapperGenerator().AsSourceGenerator()],
            parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation: compilation,
            outputCompilation: out var updatedCompilation,
            diagnostics: out var diagnostics);
        var result = driver.GetRunResult();
        var generatedSource = string.Join("\n", result.Results.SelectMany(g => g.GeneratedSources)
            .Select(g => g.SourceText.ToString()));
        var compilationErrors = updatedCompilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        return new GeneratedOutput(
            Source: generatedSource,
            Diagnostics: diagnostics,
            CompilationErrors: compilationErrors);
    }

    private static IEnumerable<MetadataReference> GetReferences()
    {
        var trustedAssemblies = (string) AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        var paths = trustedAssemblies.Split(Path.PathSeparator);
        return paths.Select(path => MetadataReference.CreateFromFile(path));
    }

    private sealed record GeneratedOutput(string Source, ImmutableArray<Diagnostic> Diagnostics,
        ImmutableArray<Diagnostic> CompilationErrors);

    private const string AttributeSource = "using Anton.Utilities.Wrappers;";
    private const string LegacyType = "using System; public readonly struct Legacy : IFormattable { public string ToString(string? format, IFormatProvider? provider) => \"legacy\"; }";
}
