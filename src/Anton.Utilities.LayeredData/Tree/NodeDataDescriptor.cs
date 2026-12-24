using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.LayeredData;

/// <summary>Runs generic code for a config known only by its key.</summary>
public interface INodeDataVisitor<out TResult>
{
    TResult Visit<T>(NodeDataKey<T> key) where T : class, INodeData<T>;
}

/// <summary>A registered config, for code that doesn't know its type.</summary>
public abstract class NodeDataDescriptor
{
    private protected NodeDataDescriptor(NodeDataKey key, Type type)
    {
        Key = key;
        Type = type;
    }

    public NodeDataKey Key { get; }
    public Type Type { get; }

    public abstract TResult Accept<TResult>(INodeDataVisitor<TResult> visitor);

    internal abstract object? Get(DataProvider provider);

    internal abstract void Write(
        Utf8JsonWriter writer,
        object value,
        JsonSerializerOptions options);

    internal abstract object? Read(ref Utf8JsonReader reader, JsonSerializerOptions options);

    /// <summary>Sets the value of the node, merging it into what the node already has.</summary>
    internal abstract void MergeInto(NodeBuilder node, object value);
}

internal sealed class NodeDataDescriptor<T>() : NodeDataDescriptor(key: T.Key.Value, type: typeof(T))
    where T : class, INodeData<T>
{
    public override TResult Accept<TResult>(INodeDataVisitor<TResult> visitor) => visitor.Visit(T.Key);

    internal override object? Get(DataProvider provider) => provider.Get<T>();

    internal override void Write(
        Utf8JsonWriter writer,
        object value,
        JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(
            writer: writer,
            value: (T) value,
            jsonTypeInfo: TypeInfo(options));
    }

    internal override object? Read(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(reader: ref reader, jsonTypeInfo: TypeInfo(options));
    }

    internal override void MergeInto(NodeBuilder node, object value)
    {
        var container = node.Node.GetOrAdd(T.Key);
        var typedValue = (T) value;
        if (container.GetValue() is not { } existing)
        {
            container.SetValue(typedValue);
            return;
        }

        var merger = LayeredServices.Merger<T>(
            services: node.SingletonServiceProvider,
            registrationMethod: T.RegistrationMethod);
        container.SetValue(merger.Merge(from: typedValue, into: existing));
    }

    private static JsonTypeInfo<T> TypeInfo(JsonSerializerOptions options)
    {
        return (JsonTypeInfo<T>) options.GetTypeInfo(typeof(T));
    }
}

/// <summary>The configs registered in the container, by key.</summary>
public sealed class NodeDataKeyRegistry
{
    private readonly Dictionary<NodeDataKey, NodeDataDescriptor> _descriptors = [];

    internal NodeDataKeyRegistry(IEnumerable<NodeDataDescriptor> descriptors)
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
