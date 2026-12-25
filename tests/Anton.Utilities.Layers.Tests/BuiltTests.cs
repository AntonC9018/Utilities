using Anton.Utilities.Building;
using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Layers.Tests.Sample;

namespace Anton.Utilities.Layers.Tests;

public sealed class BuiltTests : IDisposable
{
    private readonly TestTree _tree = new();

    public BuiltTests()
    {
        Config.Name = "name";
        Config.Credentials = new ConfigCredentialsSource();
    }

    public void Dispose() => _tree.Dispose();

    private RegistryConfig Config => _tree.Root.Builder<RegistryConfig>().Value();

    [Fact]
    public void DefaultsFillWhatNoLayerSets()
    {
        var built = _tree.Read<BuiltRegistryConfig>();

        Assert.Equal(expected: RegistryConfig.DefaultDistance, actual: built.MaxDistance);
        Assert.Equal(expected: TimeSpan.FromSeconds(0.5), actual: built.Delay);
        Assert.Equal(expected: new Percent(50), actual: built.Threshold);
    }

    [Fact]
    public void OptionalValuesStayUnset()
    {
        var built = _tree.Read<BuiltRegistryConfig>();

        Assert.Null(built.SkipAttendance);
        Assert.Null(built.Limits);
        Assert.False(built.Bonus.HasValue);
    }

    [Fact]
    public void ALayerWinsOverTheDefault()
    {
        Config.MaxDistance = 7;
        Config.Threshold = new Percent(60);

        var built = _tree.Read<BuiltRegistryConfig>();

        Assert.Equal(expected: 7, actual: built.MaxDistance);
        Assert.Equal(expected: new Percent(60), actual: built.Threshold);
    }

    [Fact]
    public void AMissingValueIsNamed()
    {
        Config.Name = null;

        var exception = Assert.Throws<RequiredValueMissingException>(() => _tree.Read<BuiltRegistryConfig>());

        Assert.Equal(expected: typeof(RegistryConfig), actual: exception.Type);
        Assert.Equal(expected: nameof(RegistryConfig.Name), actual: exception.PropertyName);
    }

    [Fact]
    public void AllFailedChecksAreReportedTogether()
    {
        Config.Name = "longer than ten";
        Config.Threshold = new Percent(101);
        Config.Delay = TimeSpan.FromSeconds(-1);

        var exception = Assert.Throws<InvalidValuesException>(() => _tree.Read<BuiltRegistryConfig>());

        Assert.Equal(expected: 3, actual: exception.Failures.Length);
        Assert.Equal(expected: "The delay is negative.", actual: exception.Failures[^1]);
    }

    [Fact]
    public void ItemsWithABuiltClassAreBuiltToo()
    {
        var rule = new GroupRule
        {
            Faculty = "M",
            Teacher = "A",
        };
        Config.Groups = [rule];

        var built = Assert.Single(_tree.Read<BuiltRegistryConfig>().Groups);

        Assert.Equal(expected: LessonType.Lab, actual: built.Type);
        Assert.Equal(expected: "A", actual: built.Teacher);
        Assert.Null(built.SubGroup);
    }
}
