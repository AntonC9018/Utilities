using Anton.Utilities.LayeredData.Tests.Parts;
using Anton.Utilities.LayeredData.Tests.Sample;
using Anton.Utilities.LayeredData.TreeEnumeration;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData.Tests;

public sealed class RegistrationTests
{
    [Fact]
    public void AForgottenProjectIsNamed()
    {
        var services = new ServiceCollection();
        services.AddPartsLayeredData();
        services.AddSingleton<IMarkerDataHelper>(new NoPathHelper());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var exception = Assert.Throws<LayeredDataNotRegisteredException>(
            () => scope.ServiceProvider.GetRequiredService<DataProvider<RegistryConfig>>());

        Assert.Equal(expected: typeof(RegistryConfig), actual: exception.Type);
        Assert.Equal(expected: "AddTestsLayeredData", actual: exception.RegistrationMethod);
    }

    [Fact]
    public void AForgottenProjectOfANestedPartIsNamed()
    {
        var services = new ServiceCollection();
        services.AddTestsLayeredData();
        using var provider = services.BuildServiceProvider();
        var merger = provider.GetRequiredService<IMerger<RegistryConfig>>();
        var config = new RegistryConfig
        {
            Limits = new(),
        };

        var exception = Assert.Throws<LayeredDataNotRegisteredException>(() => merger.Merge(from: config, into: null));

        Assert.Equal(expected: typeof(Limits), actual: exception.Type);
        Assert.Equal(expected: "AddPartsLayeredData", actual: exception.RegistrationMethod);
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

    private sealed class NoPathHelper : MarkerDataHelperBase<MarkerConfig>
    {
        public override MarkerConfig GetMarkerData(IServiceProvider sp) => new();
        public override NodePath? GetCurrentPath(MarkerConfig marker) => null;
    }
}
