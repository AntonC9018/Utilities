using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>The name of a config in the layers and in their serialized form.</summary>
public readonly record struct NodeDataKey(string Value);

public readonly record struct NodeDataKey<T>(NodeDataKey Value) where T : class, INodeData<T>
{
    public static bool operator ==(NodeDataKey<T> self, NodeDataKey other) => self.Value == other;
    public static bool operator !=(NodeDataKey<T> self, NodeDataKey other) => !(self == other);
    public static bool operator ==(NodeDataKey self, NodeDataKey<T> other) => other == self;
    public static bool operator !=(NodeDataKey self, NodeDataKey<T> other) => other != self;
}

/// <summary>A config kept in layers. Generated for <see cref="LayeredDataAttribute"/>.</summary>
public interface INodeData<T> where T : class, INodeData<T>
{
    static abstract NodeDataKey<T> Key { get; }
    static abstract IObjectOperations<T> Operations { get; }
}
