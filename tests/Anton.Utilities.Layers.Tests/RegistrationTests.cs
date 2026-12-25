using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Layers.Tests.Sample;
using Anton.Utilities.ScopedConfigs;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.Layers.Tests;

public sealed class RegistrationTests
{
    /// <summary>The registration only lists the keys, and reading a known type needs no list.</summary>
    [Fact]
    public void AConfigOfAnUnregisteredProjectCanBeRead()
    {
        using var tree = new TestTree(registerProjects: false);
        tree.Root.Builder<SharedConfig>().Value().Title = "root";

        Assert.Equal(expected: "root", actual: tree.Read<SharedConfig>().Title);
    }

    [Fact]
    public void AKeyOfAnUnregisteredProjectIsNamed()
    {
        using var tree = new TestTree(registerProjects: false);
        var provider = tree.Services.GetRequiredService<DataProvider>();

        var exception = Assert.Throws<NodeDataKeyNotFoundException>(
            () => provider.GetUntyped(SharedConfig.Key.Value));

        Assert.Equal(expected: SharedConfig.Key.Value, actual: exception.Key);
    }

    [Fact]
    public void AConfigCanBeReadByItsKey()
    {
        using var tree = new TestTree();
        tree.Leaf.Builder<SharedConfig>().Value().Title = "leaf";
        var provider = tree.Services.GetRequiredService<DataProvider>();

        object? config = provider.GetUntyped(SharedConfig.Key.Value);

        var shared = Assert.IsType<SharedConfig>(config);
        Assert.Equal(expected: "leaf", actual: shared.Title);
    }

    [Fact]
    public void RegisteringTwiceChangesNothing()
    {
        var services = new ServiceCollection();
        services.AddTestsLayeredData();
        int count = services.Count;

        services.AddTestsLayeredData();

        Assert.Equal(expected: count, actual: services.Count);
    }

    [Fact]
    public void KeysNameTheirConfigs()
    {
        using var tree = new TestTree();
        var keys = tree.Services.GetRequiredService<NodeDataKeyRegistry>();

        var types = keys.Descriptors.Select(x => x.Type)
            .ToHashSet();

        Assert.Equal(
            expected:
            [
                typeof(CountingConfig),
                typeof(MarkerConfig),
                typeof(RegistryConfig),
                typeof(SharedConfig),
                typeof(UnusualConfig),
            ],
            actual: types);
        Assert.Equal(expected: "Counting", actual: CountingConfig.Key.Value.Value);

        var shared = keys.Get(SharedConfig.Key.Value);
        var type = shared.Accept(new TypeVisitor());
        Assert.Equal(expected: typeof(SharedConfig), actual: type);
    }

    private sealed class TypeVisitor : INodeDataVisitor<Type>
    {
        public Type Visit<T>(NodeDataKey<T> key) where T : class, INodeData<T> => typeof(T);
    }
}
