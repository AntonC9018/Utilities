using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Tests;

public sealed class OutputTests
{
    [Theory]
    [InlineData("[LayeredData] public sealed partial class C { }")]
    [InlineData("[LayeredData] internal sealed partial class C { public int? X { get; init; } }")]
    [InlineData("[LayeredData] public sealed partial record C { public int? X { get; init; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int? @class { get; set; } }")]
    [InlineData("public partial class Outer { [LayeredData] public sealed partial class C { public int? X { get; set; } } }")]
    [InlineData("[LayeredData] public sealed partial class C { public Dictionary<string, int>? X { get; init; } public HashSet<int> Y { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public System.Collections.Immutable.ImmutableArray<int>? X { get; set; } }")]
    [InlineData("[LayeredData] public sealed partial class C { public Node? X { get; set; } } public sealed class Node { [Key] public int Id { get; set; } public List<Node> Children { get; set; } = []; }")]
    [InlineData("[LayeredData] public sealed partial class C { public A.Same? X { get; set; } public B.Same? Y { get; set; } } namespace A { [LayeredPart] public class Same { } } namespace B { [LayeredPart] public class Same { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public int? X { get; set; } [Merge] internal C Join(C? into) => this; [Copy] internal C Clone() => this; [Empty] internal static C Create() => new(); [Reset] internal void Clear() { } }")]
    [InlineData("[LayeredData] public sealed partial class C { public List<I> X { get; set; } = []; } public sealed class I { public string? A { get; set; } [Key] internal int Id() => 1; }")]
    [InlineData("[LayeredData] public sealed partial class C { public I? X { get; set; } } [Built] public sealed class I { public int? A { get; set; } }")]
    public void TheGeneratedCodeCompiles(string source)
    {
        var run = GeneratorRun.Of(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.CompilationErrors);
        Assert.NotEmpty(run.Files);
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

    [Fact]
    public void AnUnrelatedEditGeneratesNothingAgain()
    {
        const string config = "[LayeredData] public sealed partial class C { public int? X { get; set; } }";
        var original = GeneratorRun.Compile(config);
        var edited = GeneratorRun.Compile($"{config} // edited");

        var driver = GeneratorRun.CreateDriver()
            .RunGenerators(original)
            .RunGenerators(edited);

        var steps = driver.GetRunResult()
            .Results[0]
            .TrackedOutputSteps
            .SelectMany(x => x.Value);
        var reasons = steps.SelectMany(x => x.Outputs)
            .Select(x => x.Reason);
        Assert.All(reasons, x => Assert.Equal(expected: IncrementalStepRunReason.Cached, actual: x));
    }
}
