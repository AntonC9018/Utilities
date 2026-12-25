using Anton.Utilities.BasicOperations;
using Anton.Utilities.Layers.Tests.Sample;

namespace Anton.Utilities.Layers.Tests;

/// <summary>Layers that need neither a tree nor a container.</summary>
public sealed class LayerStackTests
{
    private readonly LayerStack _stack = new();
    private readonly StackLayer _defaults;
    private readonly StackLayer _file;
    private readonly StackLayer _flags;

    public LayerStackTests()
    {
        _defaults = _stack.Add(new("Defaults"));
        _file = _stack.Add(new("File"));
        _flags = _stack.Add(new("Flags"));
    }

    [Fact]
    public void LaterLayersWin()
    {
        var defaults = _defaults.Builder<RegistryConfig>().Value();
        defaults.MaxDistance = 1;
        defaults.Name = "default";
        _flags.Builder<RegistryConfig>().Value().MaxDistance = 2;

        var config = _stack.ConstructValue<RegistryConfig>();

        Assert.Equal(expected: 2, actual: config!.MaxDistance);
        Assert.Equal(expected: "default", actual: config.Name);
        Assert.Equal(expected: 1, actual: defaults.MaxDistance);
    }

    [Fact]
    public void AConfigThatNoLayerHasIsNull()
    {
        _file.Builder<RegistryConfig>().Enable();

        Assert.Null(_stack.ConstructValue<RegistryConfig>());
    }

    [Fact]
    public void ARemovedConfigCanBeSetAgain()
    {
        _defaults.Builder<RegistryConfig>().Value().Name = "default";
        _file.Builder<RegistryConfig>().Remove();
        Assert.Null(_stack.ConstructValue<RegistryConfig>());

        _flags.Builder<RegistryConfig>().Value().MaxDistance = 2;
        var config = _stack.ConstructValue<RegistryConfig>();

        Assert.Null(config!.Name);
        Assert.Equal(expected: 2, actual: config.MaxDistance);
    }

    [Fact]
    public void ALayerTakesBackWhatOthersSet()
    {
        var defaults = _defaults.Builder<RegistryConfig>().Value();
        defaults.Name = "default";
        defaults.MaxDistance = 1;
        defaults.Tags = ["a", "b"];
        defaults.Columns = [1, 2, 3];
        defaults.Groups = [Rule("M"), Rule("I")];

        var file = _file.Builder<RegistryConfig>();
        file.Reset(RegistryConfigProperties.Name);
        file.Clear(RegistryConfigProperties.Tags);
        file.RemoveItems(list: RegistryConfigProperties.Columns, match: x => x > 1);
        file.RemoveItem(list: RegistryConfigProperties.Groups, item: Rule("M"));
        var config = _stack.ConstructValue<RegistryConfig>();

        Assert.Null(config!.Name);
        Assert.Equal(expected: 1, actual: config.MaxDistance);
        Assert.Empty(config.Tags);
        Assert.Equal(expected: [1], actual: config.Columns);
        Assert.Equal(expected: ["I"], actual: config.Groups.Select(x => x.Faculty));
        Assert.Equal(expected: 2, actual: defaults.Groups.Count);
    }

    [Fact]
    public void ResettingTheConfigDropsEverything()
    {
        _defaults.Builder<RegistryConfig>().Value().Name = "default";
        _file.Builder<RegistryConfig>().Reset();

        var config = _stack.ConstructValue<RegistryConfig>();

        Assert.Null(config!.Name);
    }

    [Fact]
    public void APropertyThatAlwaysHasAValueIsRefusedEarly()
    {
        var file = _file.Builder<CountingConfig>();

        Assert.Throws<PropertyNotResettableException>(() => file.Reset(CountingConfigProperties.Merges));
    }

    [Fact]
    public void AnUpdateThatNeedsServicesSaysSo()
    {
        var fileConfig = _file.Builder<RegistryConfig>();
        fileConfig.AddUpdate((config, context) =>
        {
            config.Name = context.Services.ToString();
        });

        Assert.Throws<UpdateServicesMissingException>(() => _stack.ConstructValue<RegistryConfig>());
    }

    [Fact]
    public void TheHistoryListsEveryChange()
    {
        var defaults = _defaults.Builder<RegistryConfig>().Value();
        defaults.MaxDistance = 1;
        var fileConfig = _file.Builder<RegistryConfig>();
        fileConfig.AddUpdate((config, context) =>
        {
            var edit = config.Edit(context);
            edit.MaxDistance++;
            edit.Tags.Add("a");
        });
        var flagsConfig = _flags.Builder<RegistryConfig>();
        flagsConfig.AddUpdate(config =>
        {
            config.MaxDistance++;
        });

        var history = new LayerHistory();
        var config = _stack.ConstructValue<RegistryConfig>(notes: history);
        var distanceHistory = history.Of(RegistryConfigProperties.MaxDistance.Path);

        Assert.Equal(expected: 3, actual: config!.MaxDistance);
        Assert.Equal(
            expected:
            [
                "Defaults Set MaxDistance",
                "File Set MaxDistance",
                "File Added Tags[a]",
                "Flags Merged ",
            ],
            actual: history.Select(Describe));
        Assert.Equal(
            expected: ["Defaults Set MaxDistance", "File Set MaxDistance", "Flags Merged "],
            actual: distanceHistory.Select(Describe));
    }

    [Fact]
    public void TheLastLayerOfAValueIsKnown()
    {
        var defaults = _defaults.Builder<RegistryConfig>().Value();
        defaults.MaxDistance = 1;
        defaults.Name = "default";
        defaults.Appearance.Width = 1;
        defaults.Groups = [Rule("M")];
        _file.Builder<RegistryConfig>().Value().MaxDistance = 2;
        _flags.Builder<RegistryConfig>().Reset(RegistryConfigProperties.Name);

        var last = new LastLayers();
        _stack.ConstructValue<RegistryConfig>(notes: last);

        Assert.Same(expected: _file, actual: last.Of(RegistryConfigProperties.MaxDistance));
        Assert.Same(expected: _flags, actual: last.Of(RegistryConfigProperties.Name));
        Assert.Same(expected: _defaults, actual: last.Of(RegistryConfigProperties.Appearance));
        Assert.Null(last.Of(RegistryConfigProperties.Delay));

        var group = RegistryConfigProperties.Groups.Path
            .Item(item: Rule("M"), comparer: GroupRuleOperations.Instance)
            .Property(nameof(GroupRule.Type));
        Assert.Same(expected: _defaults, actual: last.Of(group));
    }

    [Fact]
    public void NotesFollowOneConfig()
    {
        _defaults.Builder<RegistryConfig>().Value();
        _defaults.Builder<CountingConfig>().Value();
        var history = new LayerHistory();
        _stack.ConstructValue<RegistryConfig>(notes: history);

        Assert.Throws<NotesReusedException>(() => _stack.ConstructValue<CountingConfig>(notes: history));
    }

    private static string Describe(LayerChange change) => $"{change.Layer} {change.Kind} {change.Path}";

    private static GroupRule Rule(string faculty)
    {
        return new()
        {
            Faculty = faculty,
        };
    }
}
