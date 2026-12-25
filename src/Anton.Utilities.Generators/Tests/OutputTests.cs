using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Tests;

public sealed class OutputTests
{
    [Theory]
    [InlineData("[LayeredData] public sealed partial class C { }")]
    [InlineData("[LayeredData] internal sealed partial class C { public int? X { get; init; } }")]
    [InlineData("[LayeredData] public sealed partial record C { public int? X { get; init; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int? @class { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public string? owner { get; set; } public int? context { get; set; } public List<int> Owner { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [Immutable] public sealed class I { [System.Text.Json.Serialization.JsonIgnore] public int A; public int? B { get; set; } public int C => A; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [Immutable] public sealed record I(int A) { public int Twice => 2 * A; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } public readonly record struct I(int A, IReadOnlyList<N>? B); [Immutable] public sealed record N(string Name);")]
    [InlineData("[Built] public sealed class C : B { public override int? X { get => base.X; } } public class B { public virtual int? X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class Key { public int? X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int? X { get; set; } public void Edit(OperationContext context) { } }")]
    [InlineData("public partial class Outer { [LayeredData] public sealed partial class C { public int? X { get; set; } } }")]
    [InlineData("[LayeredData] public sealed partial class C { public Dictionary<string, int>? X { get; init; } public HashSet<int> Y { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public System.Collections.Immutable.ImmutableArray<int>? X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public Node? X { get; set; } } public sealed class Node { [Key] public int Id { get; set; } public List<Node> Children { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public A.Same? X { get; set; } public B.Same? Y { get; set; } } namespace A { [GenerateOperations] public class Same { } } namespace B { [GenerateOperations] public class Same { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int? X { get; set; } [Merge] internal C Join(C? into) => this; [Copy] internal C Clone() => this; [Empty] internal static C Create() => new(); [Reset] internal void Clear() { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; } public sealed class I { public string? A { get; set; } [Key] internal int Id() => 1; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [Built] public sealed class I { public int? A { get; set; } }")]
    // Members that C# makes hard to set
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public record I(string A, List<int> B, int? D);")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public sealed record I(string A) { public I(int[] b) : this(\"\") { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public required string X { get; set; } public required List<int> Y { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public D? X { get; set; } } public abstract class B { public virtual string? N { get; set; } } [GenerateOperations] public sealed class D : B { public override required string? N { get; set; } }")]
    [InlineData("namespace @event.Code { [LayeredData] public sealed partial class C { public int? X { get; set; } } }")]
    [InlineData("[LayeredData] public partial class A { } [LayeredData] public partial class B : A { public int? X { get; set; } }")]
    // Names
    [InlineData("[LayeredData] public sealed partial class C { public A? X { get; set; } public a? Y { get; set; } } [GenerateOperations] public class A { } [GenerateOperations] public class a { }")]
    // Collections
    [InlineData("[LayeredData] public sealed partial class C { public List<List<int>>? X { get; set; } public Dictionary<string, HashSet<int>[]?>? Y { get; set; } public List<int[]?> Z { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public List<I>? X { get; set; } } [Built] public sealed class I { [Key] public required string Id { get; set; } public required int Size { get; set; } public int[]? Rows { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public System.Collections.Immutable.ImmutableArray<int> X { get; set; } public System.Collections.Immutable.ImmutableDictionary<string, int>? Y { get; set; } }")]
    // Handwritten parts replace what can't be generated
    [InlineData("[LayeredData] public sealed partial class C { [MergeMethod(nameof(Join))] public List<I> X { get; set; } = []; internal static List<I> Join(List<I> from, List<I> into) => from; } [GenerateOperations] public sealed class I { public int? A { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int X { get; set; } [Merge] internal C Join(C? into) => this; [Copy] internal C Clone() => this; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public sealed class I { public int? A { get; set; } } public sealed class M : IBasicOperations<I> { public I Copy(I from) => from; public I? Reset(I? x) => x; public I Empty() => new(); }")]
    [InlineData("[LayeredData] public sealed partial class C { } public struct S { } public sealed class M : IDataMapper<C, S> { public S Map(C x) => default; }")]
    [InlineData("[LayeredData] public sealed partial class C { public string? X { get; set; } } public sealed class M : IDataMapper<string, Uri> { public Uri Map(string x) => new(x); }")]
    // Defaults
    [InlineData("[LayeredData] public sealed partial class C { [Default(1)] public DayOfWeek? A { get; set; } [Default(0.1)] public float? B { get; set; } [Default(5)] public decimal? D { get; set; } [Default(65)] public byte? E { get; set; } }")]
    // Serialization
    [InlineData("[LayeredData] public sealed partial class C { public System.Drawing.Color? X { get; set; } public (int, string)? Y { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { [JsonConverter(typeof(J))] public TimeSpan? X { get; set; } [JsonConverter(typeof(JsonStringEnumConverter))] public DayOfWeek? Y { get; set; } } public sealed class J : JsonConverter<TimeSpan> { public override TimeSpan Read(ref System.Text.Json.Utf8JsonReader r, Type t, System.Text.Json.JsonSerializerOptions o) => default; public override void Write(System.Text.Json.Utf8JsonWriter w, TimeSpan v, System.Text.Json.JsonSerializerOptions o) { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [Immutable] public sealed class I { private I() { } public static I Of(int a) => new() { A = a }; public int A { get; private set; } }")]
    public void TheGeneratedCodeCompiles(string source)
    {
        var run = GeneratorRun.Of(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.CompilationErrors);
        Assert.NotEmpty(run.Files);
    }

    /// <summary>Every package can be used without the ones that build on it.</summary>
    [Theory]
    [InlineData(
        "C.Operations C.Properties C.Editor GeneratedClasses",
        "[GenerateOperations] public sealed class C { public int? X { get; set; } }",
        "BasicOperations")]
    [InlineData(
        "C.Built C.Mapper GeneratedClasses",
        "[Built] public sealed class C { [Default(1)] public int? X { get; set; } }",
        "Building")]
    [InlineData(
        "C.Built C.Editor C.Mapper C.Operations C.Properties GeneratedClasses",
        "[Built] [GenerateOperations] public sealed class C { public int? X { get; set; } }",
        "BasicOperations Building")]
    [InlineData(
        "C.Config C.Editor C.Operations C.Properties GeneratedClasses LayeredData",
        "[LayeredData] public sealed partial class C { public int? X { get; set; } }",
        "BasicOperations Layers Trees")]
    [InlineData(
        "C.Config C.Editor C.Operations C.Properties GeneratedClasses Json LayeredData Registration",
        "[LayeredData] public sealed partial class C { public int? X { get; set; } }",
        "BasicOperations Layers Layers.Json Trees")]
    [InlineData(
        "C.Config C.Editor C.Operations C.Properties GeneratedClasses LayeredData Registration",
        "[LayeredData] public sealed partial class C { public int? X { get; set; } }",
        "BasicOperations Layers ScopedConfigs Trees")]
    public void OnlyTheReferencedPackagesAreUsed(
        string files,
        string source,
        string packages)
    {
        string[] names = packages.Split(' ');
        string usings = string.Concat(names.Select(x => $"using Anton.Utilities.{x}; "));

        var run = GeneratorRun.OfPackages(source: $"{usings}{source}", packages: names);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.CompilationErrors);
        var expected = files.Split(' ')
            .Order();
        var actual = run.Files
            .Select(x => x.HintName.Replace(oldValue: ".g.cs", newValue: ""))
            .Order();
        Assert.Equal(expected: expected, actual: actual);
    }

    [Fact]
    public void AProjectWithoutLayeredDataGetsNothing()
    {
        var run = GeneratorRun.Of("public sealed class C { public int X { get; set; } }");

        Assert.Empty(run.Files);
    }

    [Theory]
    [InlineData("", "Company.Moodle", "AddMoodleLayeredData")]
    [InlineData("", "schedule-lib", "Addschedule_libLayeredData")]
    [InlineData("[assembly: LayeredDataModule(\"Everything\")]", "Company.Moodle", "AddEverything")]
    public void TheRegistrationMethodIsNamedAfterTheProject(
        string attribute,
        string assemblyName,
        string expected)
    {
        var run = GeneratorRun.Of(
            source: $"{attribute} [LayeredData] public sealed partial class C {{ }}",
            assemblyName: assemblyName);

        var registration = run.Files.Single(x => x.HintName == "Registration.g.cs");
        string text = registration.SourceText.ToString();
        Assert.Contains(
            expectedSubstring: $"IServiceCollection {expected}(this",
            actualString: text);
        Assert.Empty(run.CompilationErrors);
    }

    [Theory]
    // What the project of the part implements by hand
    [InlineData(
        "[GenerateOperations] public class I { public int X; } public class M : IMerger<I>, IBasicOperations<I> { public I Merge(I from, I? into, OperationContext context) => from; public I Copy(I from) => from; public I? Reset(I? x) => x; public I Empty() => new(); }",
        "[LayeredData] public sealed partial class C { public I? X { get; set; } }",
        "C.Operations",
        "IOperations.Instance.Merge(")]
    [InlineData(
        "public class I { } public class K : IKeyEqualityComparer<I> { public bool Equals(I? x, I? y) => true; public int GetHashCode(I x) => 1; public ItemKey KeyOf(I x) => ItemKey.Of(1); } public class M : IMerger<I>, IBasicOperations<I> { public I Merge(I from, I? into, OperationContext context) => from; public I Copy(I from) => from; public I? Reset(I? x) => x; public I Empty() => new(); }",
        "[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; }",
        "C.Operations",
        "IOperations.List.Merge(")]
    [InlineData(
        "[GenerateOperations] public class I { } public class B { } public class M : IDataMapper<I, B> { public B Map(I x) => new(); }",
        "[LayeredData] public sealed partial class C { public I? X { get; set; } }",
        "C.Built",
        "required global::B X")]
    // Mappers that only their own project can create
    [InlineData(
        "[GenerateOperations] public class I { } public class B { } public class M : IDataMapper<I, B> { internal M() { } public B Map(I x) => new(); }",
        "[LayeredData] public sealed partial class C { public I? X { get; set; } }",
        "C.Built",
        "required global::B X")]
    [InlineData(
        "[GenerateOperations] public class I { } public class B { } public class M : IDataMapper<I, B> { private M() { } internal static M Instance { get; } = new(); public B Map(I x) => new(); }",
        "[LayeredData] public sealed partial class C { public I? X { get; set; } }",
        "C.Built",
        "required global::B X")]
    [InlineData(
        "[GenerateOperations] public class I { } public class B { } internal class M : IDataMapper<I, B> { public B Map(I x) => new(); }",
        "[LayeredData] public sealed partial class C { public I? X { get; set; } }",
        "C.Built",
        "required global::B X")]
    public void HandwrittenPartsOfAnotherProjectAreUsed(
        string dependency,
        string source,
        string file,
        string expected)
    {
        var run = GeneratorRun.OfReferencing(dependency: dependency, source: source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.CompilationErrors);
        Assert.Contains(expectedSubstring: expected, actualString: run.TextOf(file));
    }

    /// <summary>Compiled record structs no longer say that they are records.</summary>
    [Fact]
    public void AnOptionalWrapperOfAnotherProjectCanBeLeftUnset()
    {
        // The members that the generator of the wrappers would add.
        const string dependency = """
            [Wrapper(OptionalType = typeof(OptionalLimit))]
            public readonly record struct Limit(int Value);

            public readonly record struct OptionalLimit(int Value)
            {
                public static OptionalLimit Null => default;
                public bool HasValue => Value != 0;
                public Limit ValueOrThrow => new(Value);
            }
            """;
        const string source = "[LayeredData] public sealed partial class C { public OptionalLimit X { get; set; } }";

        var run = GeneratorRun.OfReferencing(dependency: dependency, source: source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.CompilationErrors);
        Assert.Contains(expectedSubstring: "X.HasValue", actualString: run.TextOf("C.Operations"));
    }

    [Fact]
    public void ProjectsWithTheSameLastNameCanBeRegisteredTogether()
    {
        var run = GeneratorRun.OfReferencing(
            dependency: "[LayeredData] public sealed partial class A { }",
            source: """
                [assembly: LayeredDataModule("SharedLayeredData")]
                [LayeredData] public sealed partial class C { }
                public static class Program
                {
                    public static void Main(Microsoft.Extensions.DependencyInjection.IServiceCollection x)
                    {
                        Microsoft.Extensions.DependencyInjection.CompanySharedLayeredDataExtensions.AddSharedLayeredData(x);
                        Microsoft.Extensions.DependencyInjection.CompanyTestsLayeredDataExtensions.AddSharedLayeredData(x);
                    }
                }
                """);

        Assert.Empty(run.CompilationErrors);
        Assert.Contains(expectedSubstring: "class SharedLayeredData", actualString: run.TextOf("LayeredData"));
    }

    [Fact]
    public void AnUnrelatedEditGeneratesNothingAgain()
    {
        const string config = "[LayeredData] public sealed partial class C { public int? X { get; set; } public int Wrong { get; set; } }";
        var original = GeneratorRun.Compile(config);
        var edited = GeneratorRun.Compile($"// edited\n{config}");

        var driver = GeneratorRun.CreateDriver()
            .RunGenerators(original)
            .RunGenerators(edited);

        var steps = driver.GetRunResult()
            .Results[0]
            .TrackedOutputSteps
            .SelectMany(x => x.Value);
        var reasons = steps.SelectMany(x => x.Outputs)
            .Select(x => x.Reason);

        // Only the location of the mistake is new.
        Assert.Contains(expected: IncrementalStepRunReason.Cached, collection: reasons);
    }
}
