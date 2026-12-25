namespace Anton.Utilities.Layers;

/// <summary>A layer: its name, and what it does to each config.</summary>
/// <remarks>Any number of threads can read layers, but not while something changes them.</remarks>
public abstract class LayerData
{
    private readonly Dictionary<NodeDataKey, NodeDataContainer> _configs = new();

    private protected LayerData()
    {
    }

    public Layer Layer { get; set; } = Layer.Unnamed;

    public ICollection<NodeDataKey> ConfigKeys => _configs.Keys;
    public ICollection<NodeDataContainer> Configs => _configs.Values;

    public NodeDataContainer? GetUntyped(NodeDataKey key) => _configs.GetValueOrDefault(key);

    /// <summary>Returns null when the layer has nothing for the config.</summary>
    public NodeDataContainer<T>? Get<T>(NodeDataKey<T> key) where T : class, INodeData<T>
    {
        if (!_configs.TryGetValue(key: key.Value, value: out var container))
        {
            return null;
        }
        return Typed<T>(container);
    }

    /// <inheritdoc cref="Get{T}(NodeDataKey{T})"/>
    public NodeDataContainer<T>? Get<T>() where T : class, INodeData<T> => Get(T.Key);

    public NodeDataContainer<T> GetOrAdd<T>() where T : class, INodeData<T>
    {
        if (Get<T>() is { } existing)
        {
            return existing;
        }

        var ret = new NodeDataContainer<T>();
        _configs.Add(key: T.Key.Value, value: ret);
        return ret;
    }

    public void ClearData() => _configs.Clear();

    public override string ToString() => Layer.Value;

    private static NodeDataContainer<T> Typed<T>(NodeDataContainer container) where T : class, INodeData<T>
    {
        if (container is NodeDataContainer<T> ret)
        {
            return ret;
        }

        throw new DuplicateNodeDataKeyException(
            key: container.Key,
            first: container.Type,
            second: typeof(T));
    }
}
