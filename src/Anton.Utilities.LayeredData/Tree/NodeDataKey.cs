namespace Anton.Utilities.LayeredData;

/// <summary>The name of a config in the tree and in its serialized form.</summary>
public readonly record struct NodeDataKey(string Value);

public readonly record struct NodeDataKey<T>(NodeDataKey Value) where T : class, INodeData<T>
{
    public static bool operator ==(NodeDataKey<T> self, NodeDataKey other) => self.Value == other;
    public static bool operator !=(NodeDataKey<T> self, NodeDataKey other) => !(self == other);
    public static bool operator ==(NodeDataKey self, NodeDataKey<T> other) => other == self;
    public static bool operator !=(NodeDataKey self, NodeDataKey<T> other) => other != self;
}

/// <summary>What can be read with <see cref="DataProvider{T}"/>: a config or its built class.</summary>
public interface ILayeredData
{
    /// <summary>The method that registers the type, for the error when nobody called it.</summary>
    static abstract string RegistrationMethod { get; }
}

/// <summary>A config kept in the nodes of the tree. Generated for <see cref="LayeredDataAttribute"/>.</summary>
public interface INodeData<T> : ILayeredData
    where T : class, INodeData<T>
{
    static abstract NodeDataKey<T> Key { get; }
}
