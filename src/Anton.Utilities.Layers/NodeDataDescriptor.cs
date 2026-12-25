namespace Anton.Utilities.Layers;

/// <summary>Runs generic code for a config known only by its key.</summary>
public interface INodeDataVisitor<out TResult>
{
    TResult Visit<T>(NodeDataKey<T> key) where T : class, INodeData<T>;
}

/// <summary>A config, for code that doesn't know its type.</summary>
public abstract class NodeDataDescriptor
{
    private NodeDataDescriptor(NodeDataKey key, Type type)
    {
        Key = key;
        Type = type;
    }

    public NodeDataKey Key { get; }
    public Type Type { get; }

    public static NodeDataDescriptor Of<T>() where T : class, INodeData<T> => Typed<T>.Instance;

    public abstract TResult Accept<TResult>(INodeDataVisitor<TResult> visitor);

    private sealed class Typed<T>() : NodeDataDescriptor(key: T.Key.Value, type: typeof(T))
        where T : class, INodeData<T>
    {
        public static readonly Typed<T> Instance = new();
        public override TResult Accept<TResult>(INodeDataVisitor<TResult> visitor) => visitor.Visit(T.Key);
    }
}

/// <summary>The configs that an application knows, by key.</summary>
public sealed class NodeDataKeyRegistry
{
    private readonly Dictionary<NodeDataKey, NodeDataDescriptor> _descriptors = [];

    public NodeDataKeyRegistry(IEnumerable<NodeDataDescriptor> descriptors)
    {
        foreach (var descriptor in descriptors)
        {
            if (_descriptors.TryAdd(key: descriptor.Key, value: descriptor))
            {
                continue;
            }

            throw new DuplicateNodeDataKeyException(
                key: descriptor.Key,
                first: _descriptors[descriptor.Key].Type,
                second: descriptor.Type);
        }
    }

    public IReadOnlyCollection<NodeDataDescriptor> Descriptors => _descriptors.Values;

    public NodeDataDescriptor Get(NodeDataKey key)
    {
        return TryGet(key) ?? throw new NodeDataKeyNotFoundException(key);
    }

    public NodeDataDescriptor? TryGet(NodeDataKey key) => _descriptors.GetValueOrDefault(key);
}
