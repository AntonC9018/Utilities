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

    [Fact]
    public void Default_reference_sentinel_compiles_with_nullable_warnings_as_errors()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(OptionalText))] public readonly partial record struct Text(string Value); public readonly partial record struct OptionalText;");

        Assert.Contains(expectedSubstring: "default(string)!", actualString: output.Source);
        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Theory]
    [InlineData("object")]
    [InlineData("IDisposable")]
    public void Rejects_underlying_object_and_interface_types(string valueType)
    {
        var output = Run($"{AttributeSource}\nusing System; [Wrapper] public readonly partial record struct Bad({valueType} Value);");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0005");
    }

    [Fact]
    public void Finds_primary_constructor_in_another_partial_declaration()
    {
        var output = Run($"{AttributeSource}\n[Wrapper] public readonly partial record struct Id; public readonly partial record struct Id(int Value);");

        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Fact]
    public void Explicit_formatting_implementations_are_forwarded_through_interfaces()
    {
        const string source = "using System; using System.Globalization; using System.Text; public readonly struct ExplicitFormat : ISpanFormattable { string IFormattable.ToString(string? format, IFormatProvider? provider) => \"ok\"; bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) { destination[0] = 'x'; charsWritten = 1; return true; } public override string ToString() => \"ok\"; }";
        var output = Run($"{AttributeSource}\n{source}\n[Wrapper] public readonly partial record struct Formatted(ExplicitFormat Value);");

        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
        Assert.Contains(expectedSubstring: "ISpanFormattable) Value).TryFormat", actualString: output.Source);
    }

    [Fact]
    public void Rejects_reusing_an_optional_type_for_two_wrappers()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(OptionalValue))] public readonly partial record struct First(int Value); [Wrapper(OptionalType = typeof(OptionalValue))] public readonly partial record struct Second(int Value); public readonly partial record struct OptionalValue;");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0002");
        Assert.Empty(output.CompilationErrors);
    }

    [Fact]
    public void Escapes_keyword_identifiers_in_generated_sources()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(@event), NullSentinelMember = nameof(@default))] public readonly partial record struct @class(int Value) {{ internal const int @default = -1; }} public readonly partial record struct @event;");

        Assert.Empty(output.Diagnostics);
        Assert.True(output.CompilationErrors.IsEmpty, output.Source);
        Assert.Contains(expectedSubstring: "record struct @class", actualString: output.Source);
        Assert.Contains(expectedSubstring: "record struct @event", actualString: output.Source);
    }

    [Fact]
    public void FormatsNativeDynamicAndKeywordValueTypes()
    {
        var output = Run($"{AttributeSource}\nusing System.Collections.Generic; public readonly struct @class {{ }} [Wrapper] public readonly partial record struct Native(nint Value); [Wrapper] public readonly partial record struct NativeUnsigned(nuint Value); [Wrapper] public readonly partial record struct DynamicList(List<dynamic> Value); [Wrapper] public readonly partial record struct Keyword(@class Value);");

        Assert.Empty(output.Diagnostics);
        Assert.True(output.CompilationErrors.IsEmpty, output.Source);
        Assert.Contains(expectedSubstring: "operator nint", actualString: output.Source);
        Assert.Contains(expectedSubstring: "operator nuint", actualString: output.Source);
        Assert.Contains(expectedSubstring: "global::System.Collections.Generic.List<dynamic>", actualString: output.Source);
        Assert.Contains(expectedSubstring: "operator global::@class", actualString: output.Source);
    }

    [Fact]
    public void UsesOnlyThePrimaryConstructorParameterNamedValue()
    {
        var output = Run($"{AttributeSource}\n[Wrapper] public readonly partial record struct Bad(int Other) {{ public Bad(string Value) : this(0) {{ }} }}");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0001");
        Assert.Empty(output.Source);
    }

    [Theory]
    [InlineData("System.ValueType")]
    [InlineData("System.Enum")]
    public void RejectsBaseTypesUnsupportedByGeneratedConversions(string valueType)
    {
        var output = Run($"{AttributeSource}\n[Wrapper] public readonly partial record struct Bad({valueType} Value);");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0005");
    }

    [Theory]
    [InlineData("int*")]
    [InlineData("delegate*<void>")]
    public void RejectsUnsafePointerValueTypes(string valueType)
    {
        var output = Run($"{AttributeSource}\n[Wrapper] public unsafe readonly partial record struct Bad({valueType} Value);");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0005");
    }

    [Fact]
    public void RejectsFileLocalWrappers()
    {
        var output = Run($"{AttributeSource}\n[Wrapper] file readonly partial record struct Local(int Value);");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0004");
    }

    [Fact]
    public void RejectsFileLocalOptionalTypes()
    {
        var output = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(LocalOptional))] public readonly partial record struct Value(int Value); file readonly partial record struct LocalOptional;");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == "AUW0002");
    }

    [Fact]
    public void RejectsGeneratedSignatureConflictsAndAccessibilityMismatch()
    {
        var conflicts = Run($"{AttributeSource}\n[Wrapper] public readonly partial record struct Bad(int Value) {{ public static explicit operator Bad(int value) => new(value); }}");
        var accessibility = Run($"{AttributeSource}\n[Wrapper(OptionalType = typeof(PublicOptional))] internal readonly partial record struct InternalValue(int Value); public readonly partial record struct PublicOptional;");

        Assert.Contains(conflicts.Diagnostics, diagnostic => diagnostic.Id == "AUW0006");
        Assert.Contains(accessibility.Diagnostics, diagnostic => diagnostic.Id == "AUW0007");
    }

    [Fact]
    public void SameNamedWrappersInDifferentNamespaces_GetUniqueHintNames()
    {
        var output = Run($"{AttributeSource}\nnamespace A {{ [Wrapper] public readonly partial record struct Id(int Value); }} namespace B {{ [Wrapper] public readonly partial record struct Id(int Value); }}");

        Assert.Equal(expected: 2, actual: output.GeneratedSourceCount);
        Assert.Empty(output.Diagnostics);
        Assert.Empty(output.CompilationErrors);
    }

    [Theory]
    [InlineData("[Wrapper] public record struct Bad(int Value);", "AUW0001")]
    [InlineData("[Wrapper] public readonly partial record struct Bad(int First, int Second);", "AUW0001")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad))] public readonly partial record struct Good(int Value); public readonly partial record struct OptionalBad { public int HasValue { get; } }", "AUW0006")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value); public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value) { internal const string Missing = \"x\"; } public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value) { private const int Missing = -1; } public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value) { internal static int Missing = -1; } public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper(OptionalType = typeof(OptionalBad), NullSentinelMember = nameof(Missing))] public readonly partial record struct Good(int Value) { internal static int Missing { private get; set; } } public readonly partial record struct OptionalBad;", "AUW0003")]
    [InlineData("[Wrapper] public readonly partial record struct Generic<T>(T Value);", "AUW0004")]
    [InlineData("public partial class Container { [Wrapper] public readonly partial record struct Nested(int Value); }", "AUW0004")]
    public void Reports_invalid_declarations(string declarations, string diagnosticId)
    {
        var output = Run($"{AttributeSource}\n{declarations}");

        Assert.Contains(output.Diagnostics, diagnostic => diagnostic.Id == diagnosticId);
    }

    [Fact]
    public void UnrelatedCosmeticEdit_ReusesIncrementalOutputs()
    {
        const string source = "using Anton.Utilities.Wrappers; [Wrapper] public readonly partial record struct Id(int Value); public class Unrelated { }";
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var originalTree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var compilation = CreateCompilation(originalTree);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new WrapperGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(
                IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        var editedTree = CSharpSyntaxTree.ParseText(
            source.Replace("public class Unrelated", "// cosmetic edit\npublic class Unrelated", StringComparison.Ordinal),
            parseOptions);
        var editedCompilation = compilation.ReplaceSyntaxTree(oldTree: originalTree, newTree: editedTree);
        driver = driver.RunGenerators(editedCompilation);

        var trackedSteps = driver.GetRunResult().Results[0].TrackedSteps;
        var outputs = trackedSteps.Values.SelectMany(static steps => steps);
        static bool HasCachedOutput(IncrementalGeneratorRunStep step)
        {
            return step.Outputs.Any(output => output.Reason == IncrementalStepRunReason.Cached);
        }

        Assert.Contains(outputs, HasCachedOutput);
    }

    private static GeneratedOutput Run(string source)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var syntaxTrees = ImmutableArray.Create(CSharpSyntaxTree.ParseText(source, parseOptions));
        var compilation = CreateCompilation(syntaxTrees.ToArray());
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
            GeneratedSourceCount: result.Results
                .SelectMany(g => g.GeneratedSources)
                .Count(),
            Diagnostics: diagnostics,
            CompilationErrors: compilationErrors);
    }

    private static CSharpCompilation CreateCompilation(params SyntaxTree[] syntaxTrees)
    {
        var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable)
            .WithAllowUnsafe(true)
            .WithGeneralDiagnosticOption(ReportDiagnostic.Error);
        return CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: syntaxTrees,
            references: GetReferences(),
            options: compilationOptions);
    }

    private static IEnumerable<MetadataReference> GetReferences()
    {
        var trustedAssemblies = (string) AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        // The assembly comes along with the generator, so it isn't among the trusted ones.
        string attributes = typeof(WrapperAttribute).Assembly.Location;
        var paths = trustedAssemblies.Split(Path.PathSeparator)
            .Append(attributes)
            .Distinct();
        return paths.Select(path => MetadataReference.CreateFromFile(path));
    }

    private sealed record GeneratedOutput(string Source, int GeneratedSourceCount,
        ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<Diagnostic> CompilationErrors);

    private const string AttributeSource = "using Anton.Utilities.Wrappers;";
    private const string LegacyType = "using System; public readonly struct Legacy : IFormattable { public string ToString(string? format, IFormatProvider? provider) => \"legacy\"; }";
}
