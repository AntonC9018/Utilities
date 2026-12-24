namespace Anton.Utilities.LayeredData.Generators.Tests;

public sealed class DiagnosticTests
{
    [Theory]
    // Types
    [InlineData("AUL0001", "[LayeredData] public sealed class C { }")]
    [InlineData("AUL0001", "public class Outer { [LayeredData] public sealed partial class C { } }")]
    [InlineData("AUL0002", "[LayeredData] public abstract partial class C { }")]
    [InlineData("AUL0002", "[LayeredData] public sealed partial class C<T> { }")]
    [InlineData("AUL0010", "[LayeredData] public sealed partial class C { public C(int x) { } }")]
    // Properties
    [InlineData("AUL0003", "[LayeredData] public sealed partial class C { public int X { get; set; } }")]
    [InlineData("AUL0003", "[LayeredData] public sealed partial class C { public bool X { get; set; } }")]
    [InlineData("AUL0004", "[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; } public sealed class I { }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public Queue<int>? X { get; set; } }")]
    [InlineData("AUL0005", "[LayeredData] public sealed partial class C { public I[] X { get; set; } = []; } public sealed class I { [Key] public int K { get; set; } }")]
    [InlineData("AUL0006", "[LayeredData] public sealed partial class C { public int? X { get; } }")]
    [InlineData("AUL0011", "[LayeredData] public sealed partial class C { public B? X { get; set; } } public abstract class B { }")]
    [InlineData("AUL0012", "[LayeredData] public sealed partial class C { public int? X { get; set; } = 1; }")]
    [InlineData("AUL0014", "[LayeredData] public sealed partial class C { public string X { get; set; } = null!; }")]
    // Roles
    [InlineData("AUL0007", "[LayeredData] public sealed partial class C { [Copy] internal static C A(C x) => x; [Copy] internal C B() => this; }")]
    [InlineData("AUL0008", "[LayeredData] public sealed partial class C { [Copy] internal static int A(C x) => 1; }")]
    [InlineData("AUL0009", "[LayeredData] public sealed partial class C { [Copy] private C A() => this; }")]
    [InlineData("AUL0017", "[LayeredData] public sealed partial class C { [MergeMethod(\"Nope\")] public int? X { get; set; } }")]
    [InlineData("AUL0018", "public class B { [Copy] internal B A() => this; } [LayeredData] public sealed partial class C : B { }")]
    // Defaults and validation
    [InlineData("AUL0015", "[LayeredData] public sealed partial class C { [Optional] [Default(1)] public int? X { get; set; } }")]
    [InlineData("AUL0015", "[LayeredData] public sealed partial class C { [Default(1)] public required int X { get; set; } }")]
    [InlineData("AUL0016", "[LayeredData] public sealed partial class C { [Default(\"a\")] public int? X { get; set; } }")]
    [InlineData("AUL0017", "[LayeredData] public sealed partial class C { [DefaultMethod(\"D\")] public int? X { get; set; } internal static string D() => \"\"; }")]
    [InlineData("AUL0019", "[LayeredData] public sealed partial class C { [Compare(\"Y\")] public string? X { get; set; } }")]
    // Serialization
    [InlineData("AUL0020", "[LayeredData] public sealed partial class C { [JsonExtensionData] public Dictionary<string, object>? X { get; set; } }")]
    // Hierarchies
    [InlineData("AUL0021", "[OpenHierarchy] public abstract class B { } public sealed class D<T> : B { }")]
    // Handwritten classes
    [InlineData("AUL0022", "public sealed class I { public int? X { get; set; } } public static class O { private sealed class M : IMerger<I> { public I Merge(I from, I? into) => from; } }")]
    [InlineData("AUL0023", "public sealed class I { } public class M : IMerger<I> { public I Merge(I from, I? into) => from; } public class N : IMerger<I> { public I Merge(I from, I? into) => from; }")]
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
