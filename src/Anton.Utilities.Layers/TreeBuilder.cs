namespace Anton.Utilities.Layers;

/// <summary>A tree of layers.</summary>
/// <param name="singletonServiceProvider">For code that builds the tree with services.</param>
public sealed class TreeBuilder(IServiceProvider? singletonServiceProvider = null)
{
    public IServiceProvider? SingletonServiceProvider { get; } = singletonServiceProvider;
    public MutableNode BaseNode { get; } = new();
    public NodeBuilder Defaults => CreateBuilder(BaseNode);

    public NodeBuilder AddNode(Layer layer) => Defaults.AddLayer(layer);

    public NodeBuilder CreateBuilder(MutableNode node)
    {
        return new(node: node, singletonServiceProvider: SingletonServiceProvider);
    }
}

public readonly struct NodeBuilder(MutableNode node, IServiceProvider? singletonServiceProvider = null)
    : IEquatable<NodeBuilder>
{
    public MutableNode Node { get; } = node;
    public IServiceProvider? SingletonServiceProvider { get; } = singletonServiceProvider;

    public bool IsNull => Node is null;

    public NodeDataBuilder<T> Builder<T>() where T : class, INodeData<T> => new(Node);

    /// <param name="key">Only says which config to build.</param>
    public NodeDataBuilder<T> Builder<T>(NodeDataKey<T> key) where T : class, INodeData<T> => Node.Builder(key);

    public void ClearData() => Node.ClearData();

    public NodeBuilder AddLayer(Layer layer)
    {
        var node = new MutableNode
        {
            Layer = layer,
        };
        Node._childNodes.Add(node);
        return CreateNodeBuilder(node);
    }

    public NodeBuilder CreateNodeBuilder(MutableNode node)
    {
        if (!Node._childNodes.Contains(node))
        {
            throw new NodeNotChildException();
        }
        return new(node: node, singletonServiceProvider: SingletonServiceProvider);
    }

    public void RemoveNode(MutableNode node)
    {
        if (!Node._childNodes.Remove(node))
        {
            throw new NodeNotChildException();
        }
    }

    public void Configure(Action<NodeBuilder> configure) => configure(this);

    public bool Equals(NodeBuilder other) => ReferenceEquals(objA: other.Node, objB: Node);
    public override bool Equals(object? obj) => obj is NodeBuilder other && Equals(other);
    public override int GetHashCode() => Node?.GetHashCode() ?? 0;
    public static bool operator ==(NodeBuilder left, NodeBuilder right) => left.Equals(right);
    public static bool operator !=(NodeBuilder left, NodeBuilder right) => !(left == right);
}
