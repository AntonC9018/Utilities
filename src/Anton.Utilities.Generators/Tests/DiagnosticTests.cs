namespace Anton.Utilities.Generators.Tests;

public sealed class DiagnosticTests
{
    [Theory]
    // Types
    [InlineData("AUL0001", "[LayeredData] public sealed class C { }")]
    [InlineData("AUL0001", "public class Outer { [LayeredData] public sealed partial class C { } }")]
    [InlineData("AUL0002", "[LayeredData] public abstract partial class C { }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C<T> { }")]
    [InlineData("AUL0002", "public static partial class O { [LayeredData] private sealed partial class C { } }")]
    [InlineData("AUL0002", "[LayeredData] public static partial class C { }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public class I : List<int> { }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [Built] [Immutable] public sealed class I { }")]
    [InlineData("AUL0002", "[OpenHierarchy] [Built] public abstract class B { }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C { public int? BuiltC { get; set; } }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; } public sealed class I { [Key] public K? Id { get; set; } } public sealed class K { }")]
    [InlineData("AUL0010", "[LayeredData] public sealed partial class C { public C(int x) { } }")]
    // Properties
    [InlineData("AUL0003", "[LayeredData] public sealed partial class C { public int X { get; set; } }")]
    [InlineData("AUL0003", "[LayeredData] public sealed partial class C { public bool X { get; set; } }")]
    [InlineData("AUL0004", "[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; } public sealed class I { }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public Queue<int>? X { get; set; } }")]
    [InlineData("AUL0003", "[LayeredData] public sealed partial class C { public required int X { get; set; } }")]
    [InlineData("AUL0004", "[LayeredData] public sealed partial class C { public List<B> X { get; set; } = []; } [OpenHierarchy] public abstract class B { } public sealed class D : B { }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public int[,]? X { get; set; } }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public IReadOnlyList<List<int>>? X { get; set; } }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public Dictionary<string, Queue<int>>? X { get; set; } }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public List<List<I>>? X { get; set; } } [GenerateOperations] public sealed class I { }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public I[] X { get; set; } = []; } public sealed class I { [Key] public int K { get; set; } }")]
    [InlineData("AUL0006", "[LayeredData] public sealed partial class C { public int? X { get; } }")]
    [InlineData("AUL0011", "[LayeredData] public sealed partial class C { public B? X { get; set; } } public abstract class B { }")]
    [InlineData("AUL0011", "[LayeredData] public sealed partial class C { public B? X { get; set; } } public class B { } public sealed class D : B { }")]
    [InlineData("AUL0011", "[LayeredData] public sealed partial class C { public List<B>? X { get; set; } } public class B { [Key] public int? K { get; set; } } public sealed class D : B { }")]
    [InlineData("AUL0012", "[LayeredData] public sealed partial class C { public I X { get; set; } = new() { A = 1 }; } [GenerateOperations] public sealed class I { public int? A { get; set; } }")]
    [InlineData("AUL0012", "[LayeredData] public sealed partial class C { public List<int> X { get; set; } = new([1]); }")]
    [InlineData("AUL0012", "[LayeredData] public sealed partial class C { public List<int> X { get; set; } = Defaults(); private static List<int> Defaults() => [1]; }")]
    [InlineData("AUL0012", "[LayeredData] public sealed partial class C { public int? X { get; set; } = 1; }")]
    [InlineData("AUL0014", "[LayeredData] public sealed partial class C { public string X { get; set; } = null!; }")]
    // Roles
    [InlineData("AUL0007", "[LayeredData] public sealed partial class C { [Copy] internal static C A(C x) => x; [Copy] internal C B() => this; }")]
    [InlineData("AUL0008", "[LayeredData] public sealed partial class C { [Copy] internal static int A(C x) => 1; }")]
    [InlineData("AUL0009", "[LayeredData] public sealed partial class C { [Copy] private C A() => this; }")]
    [InlineData("AUL0017", "[LayeredData] public sealed partial class C { [MergeMethod(\"Nope\")] public int? X { get; set; } }")]
    [InlineData("AUL0018", "public class B { [Copy] internal B A() => this; } [LayeredData] public sealed partial class C : B { }")]
    [InlineData("AUL0018", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public sealed class I { [Default(1)] public int? A { get; set; } }")]
    [InlineData("AUL0018", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public sealed class I { [Range(1, 2)] public int? A { get; set; } }")]
    [InlineData("AUL0018", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [GenerateOperations] public sealed class I { [Validate] internal static void Check(I x) { } }")]
    // Defaults and validation
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(1.5)] public int? X { get; set; } }")]
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(300)] public byte? X { get; set; } }")]
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(-1)] public uint? X { get; set; } }")]
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(7)] public DayOfWeek? X { get; set; } }")]
    [InlineData("AUL0015", "[LayeredData] public sealed partial class C { [Optional] [Default(1)] public int? X { get; set; } }")]
    [InlineData("AUL0015", "[LayeredData] public sealed partial class C { [Default(1)] public List<int> X { get; set; } = []; }")]
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(\"a\")] public int? X { get; set; } }")]
    [InlineData("AUL0017", "[LayeredData] public sealed partial class C { [DefaultMethod(\"D\")] public int? X { get; set; } internal static string D() => \"\"; }")]
    [InlineData("AUL0019", "[LayeredData] public sealed partial class C { [Compare(\"Y\")] public string? X { get; set; } }")]
    // Serialization
    [InlineData("AUL0020", "[LayeredData] public sealed partial class C { [JsonExtensionData] public Dictionary<string, object>? X { get; set; } }")]
    [InlineData("AUL0020", "[LayeredData] public sealed partial class C { [JsonConverter(typeof(J))] public int? X { get; set; } private sealed class J : JsonConverter<int> { public override int Read(ref System.Text.Json.Utf8JsonReader r, Type t, System.Text.Json.JsonSerializerOptions o) => 1; public override void Write(System.Text.Json.Utf8JsonWriter w, int v, System.Text.Json.JsonSerializerOptions o) { } } }")]
    [InlineData("AUL0026", "[LayeredData] public sealed partial class C { public B? X { get; set; } } [Immutable] public abstract class B { }")]
    [InlineData("AUL0026", "[LayeredData] public sealed partial class C { public B? X { get; set; } } [Immutable] public class B { } public sealed class D : B { }")]
    [InlineData("AUL0026", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [Immutable] public sealed class I(int first) { public int Second { get; } = first; }")]
    [InlineData("AUL0026", "[LayeredData] public sealed partial class C { public I? X { get; set; } } [Immutable] public sealed partial class I { private readonly string _filledByAnotherGenerator; }")]
    // Hierarchies
    [InlineData("AUL0021", "[OpenHierarchy] public abstract class B { } public sealed class D<T> : B { }")]
    // Names
    [InlineData("AUL0025", "namespace A { [LayeredData] public sealed partial class C { } } namespace B { [LayeredData] public sealed partial class C { } }")]
    [InlineData("AUL0025", "[OpenHierarchy] public abstract class R { } namespace A { public sealed class D : R { } } namespace B { public sealed class D : R { } }")]
    [InlineData("AUL0028", "[GenerateOperations] public sealed class C { } public sealed class COperations { }")]
    [InlineData("AUL0028", "[GenerateOperations] public sealed class C { } public sealed class CEditorExtensions { }")]
    [InlineData("AUL0028", "[Built] public sealed class C { } public sealed class CMapper { }")]
    // Handwritten classes
    [InlineData("AUL0002", "public sealed class I { } public class A { } public class M : IDataMapper<I, A> { public A Map(I x) => new(); } public class N : IDataMapper<I, string> { public string Map(I x) => \"\"; }")]
    [InlineData("AUL0022", "public class M : IMerger<int?> { public int? Merge(int? from, int? into, OperationContext context) => from; }")]
    [InlineData("AUL0022", "public sealed class I { public int? X { get; set; } } public static class O { private sealed class M : IMerger<I> { public I Merge(I from, I? into, OperationContext context) => from; } }")]
    [InlineData("AUL0023", "public sealed class I { } public class M : IMerger<I> { public I Merge(I from, I? into, OperationContext context) => from; } public class N : IMerger<I> { public I Merge(I from, I? into, OperationContext context) => from; }")]
    [InlineData("AUL0022", "public sealed class I { } public sealed class M(int x) : IMerger<I> { public int X => x; public I Merge(I from, I? into, OperationContext context) => from; }")]
    [InlineData("AUL0024", "[assembly: LayeredDataModule(\"a b\")] [LayeredData] public sealed partial class C { }")]
    public void Reports(string id, string source)
    {
        var run = GeneratorRun.Of(source);

        var ids = run.Diagnostics.Select(x => x.Id);
        Assert.Equal(expected: [id], actual: ids);
    }

    /// <summary>A mistake is reported once, and doesn't also break the generated code.</summary>
    [Theory]
    [InlineData("[LayeredData] public sealed partial class C { public int X { get; set; } public string? Y { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { [Copy] internal static int A(C x) => 1; public List<string> Y { get; set; } = []; }")]
    public void GeneratesTheRestDespiteAMistake(string source)
    {
        var run = GeneratorRun.Of(source);

        Assert.Single(run.Diagnostics);
        Assert.NotEmpty(run.Files);
        Assert.Empty(run.CompilationErrors);
    }

    /// <summary>The project of the base class can't know that this one merges it.</summary>
    [Fact]
    public void AProblemInABaseClassOfAnotherProjectIsReportedHere()
    {
        var run = GeneratorRun.OfReferencing(
            dependency: "public class Base { public int X { get; set; } }",
            source: "[LayeredData] public sealed partial class C : Base { }");

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal(expected: "AUL0003", actual: diagnostic.Id);
        Assert.True(diagnostic.Location.IsInSource);
    }

    /// <summary>Nothing generates operations for a class that is only built in its own project.</summary>
    [Fact]
    public void AClassThatAnotherProjectOnlyBuildsCannotMerge()
    {
        var run = GeneratorRun.OfReferencing(
            dependency: "[Built] public sealed class I { public int? A { get; set; } }",
            source: "[LayeredData] public sealed partial class C { public I? X { get; set; } }");

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal(expected: "AUL0027", actual: diagnostic.Id);
    }

    /// <summary>The compiler reports such code, and the generator has to survive it.</summary>
    [Theory]
    [InlineData("[LayeredData] public sealed partial class C { public List<> X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public Missing X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { [JsonIgnore(Condition = (JsonIgnoreCondition) 99)] public int? X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { } public sealed class M : IDataMapper<C, Missing> { public Missing Map(C x) => null!; }")]
    [InlineData("[LayeredData] public sealed partial class C { } public sealed class M : IMerger<Missing> { }")]
    [InlineData("[LayeredData] public sealed partial class")]
    [InlineData("[LayeredData] public sealed partial class C { public int? X { get; set; } public int? X { get; set; } }")]
    public void IncompleteCodeDoesNotStopTheGenerator(string source)
    {
        var run = GeneratorRun.Of(source);

        Assert.DoesNotContain(run.Diagnostics, x => x.Id == "CS8785");
    }

    [Fact]
    public void ADiagnosticPointsAtItsProperty()
    {
        var run = GeneratorRun.Of("[LayeredData] public sealed partial class C { public int Wrong { get; set; } }");

        var location = Assert.Single(run.Diagnostics).Location;
        string text = location.SourceTree!
            .GetText()
            .ToString(location.SourceSpan);
        Assert.Equal(expected: "Wrong", actual: text);
    }
}
