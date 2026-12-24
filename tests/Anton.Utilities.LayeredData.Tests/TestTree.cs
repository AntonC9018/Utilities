using System.Text;
using Anton.Utilities.LayeredData.Tests.Sample;
using Anton.Utilities.LayeredData.TreeEnumeration;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData.Tests;

/// <summary>A tree with three layers, one inside the other, and the services that read it.</summary>
internal sealed class TestTree : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public TestTree(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddTestsLayeredData();
        services.AddPartsLayeredData();
        services.AddSingleton<IMarkerDataHelper>(new LeafMarkerHelper(this));
        configure?.Invoke(services);

        _provider = services.BuildServiceProvider(validateScopes: true);
        _scope = _provider.CreateScope();
        Builder = _provider.GetRequiredService<TreeBuilder>();
        Middle = Builder.AddNode(new Layer("Middle"));
        Leaf = Middle.AddLayer(new Layer("Leaf"));
    }

    public TreeBuilder Builder { get; }
    public NodeBuilder Root => Builder.Defaults;
    public NodeBuilder Middle { get; }
    public NodeBuilder Leaf { get; }

    public IServiceProvider Services => _scope.ServiceProvider;

    public NodePath LeafPath => new([Root.Node, Middle.Node, Leaf.Node]);

    /// <summary>Reads the config, or the built class, that the leaf ends up with.</summary>
    public T Read<T>() where T : class, ILayeredData
    {
        var provider = Services.GetRequiredService<DataProvider<T>>();
        var ret = provider.Get();
        Assert.NotNull(ret);
        return ret;
    }

    /// <summary>Saves the values set at the root.</summary>
    public async Task<string> Write()
    {
        var serializer = Services.GetRequiredService<TreeSerializer>();
        using var output = new MemoryStream();
        await serializer.SerializeValues(layers: [Root.Node], output: output);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    public async Task ReadIntoRoot(string json)
    {
        var serializer = Services.GetRequiredService<TreeSerializer>();
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        using var input = new MemoryStream(bytes);
        await serializer.DeserializeValues(input: input, findLayer: (_, _) => Root);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private sealed class LeafMarkerHelper(TestTree tree) : MarkerDataHelperBase<MarkerConfig>
    {
        private readonly MarkerConfig _marker = new()
        {
            LayerName = "Leaf",
        };

        public override MarkerConfig GetMarkerData(IServiceProvider sp) => _marker;
        public override NodePath? GetCurrentPath(MarkerConfig marker) => tree.LeafPath;
    }
}
