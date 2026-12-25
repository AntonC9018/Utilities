using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.Layers.Json;

/// <summary>The serialized form of one config, for code that doesn't know its type.</summary>
internal abstract class ConfigJson
{
    public abstract void Write(
        Utf8JsonWriter writer,
        object value,
        JsonSerializerOptions options);

    public abstract object? Read(ref Utf8JsonReader reader, JsonSerializerOptions options);
    public abstract void MergeInto(LayerData layer, object value);

    public sealed class Factory : INodeDataVisitor<ConfigJson>
    {
        public static readonly Factory Instance = new();
        public ConfigJson Visit<T>(NodeDataKey<T> key) where T : class, INodeData<T> => new ConfigJson<T>();
    }
}

internal sealed class ConfigJson<T> : ConfigJson where T : class, INodeData<T>
{
    public override void Write(
        Utf8JsonWriter writer,
        object value,
        JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(
            writer: writer,
            value: (T) value,
            jsonTypeInfo: TypeInfo(options));
    }

    public override object? Read(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(reader: ref reader, jsonTypeInfo: TypeInfo(options));
    }

    public override void MergeInto(LayerData layer, object value)
    {
        var builder = layer.Builder<T>();
        builder.MergeValue((T) value);
    }

    private static JsonTypeInfo<T> TypeInfo(JsonSerializerOptions options)
    {
        return (JsonTypeInfo<T>) options.GetTypeInfo(typeof(T));
    }
}
