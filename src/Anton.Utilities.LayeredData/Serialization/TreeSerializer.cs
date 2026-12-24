using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Anton.Utilities.LayeredData;

public readonly record struct PendingConfig(NodeDataKey Key, object Value);

/// <summary>The values read for one layer, before they go into its node.</summary>
public sealed class PendingConfigs : List<PendingConfig>;

/// <summary>Writes and reads the values set in the nodes of a tree. Updates are not saved.</summary>
public sealed class TreeSerializer
{
    /// <summary>The name of the <see cref="JsonSerializerOptions"/> it uses.</summary>
    public const string ServiceKey = "LayeredConfig";

    private const string LayerNameProperty = "$LayerName";

    private readonly JsonSerializerOptions _jsonOptions;
    private readonly NodeDataKeyRegistry _keys;

    public TreeSerializer(IOptionsMonitor<JsonSerializerOptions> jsonOptions, NodeDataKeyRegistry keys)
    {
        _jsonOptions = jsonOptions.Get(ServiceKey);
        _keys = keys;
    }

    public async Task SerializeValues(
        IEnumerable<MutableNode> layers,
        Stream output,
        bool serializeLayerName = true)
    {
        await using var writer = new Utf8JsonWriter(
            utf8Json: output,
            options: _jsonOptions.ToWriterOptions());
        writer.WriteStartArray();
        foreach (var layer in layers)
        {
            writer.WriteStartObject();
            if (serializeLayerName)
            {
                writer.WriteString(propertyName: LayerNameProperty, value: layer.Layer.Value);
            }
            WriteConfigs(writer: writer, layer: layer);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        await writer.FlushAsync();
    }

    private void WriteConfigs(Utf8JsonWriter writer, MutableNode layer)
    {
        // The nodes keep no order, and a file should only change where its values do.
        var configs = layer.Configs.OrderBy(
            keySelector: x => x.Key.Value,
            comparer: StringComparer.Ordinal);
        foreach (var config in configs)
        {
            if (config.Container.GetValue() is not { } value)
            {
                continue;
            }

            writer.WritePropertyName(config.Key.Value);
            var descriptor = _keys.Get(config.Key);
            descriptor.Write(
                writer: writer,
                value: value,
                options: _jsonOptions);
        }
    }

    /// <summary>
    /// Reads every layer and puts its values into the node that <paramref name="findLayer"/>
    /// returns, merging them into what the node already has.
    /// </summary>
    public async Task DeserializeValues(
        Stream input,
        Func<Layer?, PendingConfigs, NodeBuilder> findLayer)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);
        var json = buffer.GetBuffer().AsSpan(start: 0, length: (int) buffer.Length);
        if (json.StartsWith(Encoding.UTF8.Preamble))
        {
            json = json[Encoding.UTF8.Preamble.Length..];
        }
        ReadLayers(json: json, findLayer: findLayer);
    }

    private void ReadLayers(ReadOnlySpan<byte> json, Func<Layer?, PendingConfigs, NodeBuilder> findLayer)
    {
        var reader = new Utf8JsonReader(jsonData: json, options: _jsonOptions.ToReaderOptions());
        reader.Read();
        Expect(reader: reader, expected: JsonTokenType.StartArray);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            Expect(reader: reader, expected: JsonTokenType.StartObject);
            var configs = ReadLayer(reader: ref reader, layer: out var layer);
            var node = findLayer(arg1: layer, arg2: configs);
            foreach (var config in configs)
            {
                var descriptor = _keys.Get(config.Key);
                descriptor.MergeInto(node: node, value: config.Value);
            }
        }
    }

    private PendingConfigs ReadLayer(ref Utf8JsonReader reader, out Layer? layer)
    {
        layer = null;
        var ret = new PendingConfigs();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            string propertyName = reader.GetString()!;
            reader.Read();
            if (propertyName == LayerNameProperty)
            {
                Expect(reader: reader, expected: JsonTokenType.String);
                layer = new Layer(reader.GetString()!);
                continue;
            }

            var key = new NodeDataKey(propertyName);
            if (_keys.TryGet(key) is not { } descriptor)
            {
                throw new InvalidConfigKeyException(propertyName);
            }

            if (descriptor.Read(reader: ref reader, options: _jsonOptions) is { } value)
            {
                ret.Add(new(Key: key, Value: value));
            }
        }
        return ret;
    }

    private static void Expect(in Utf8JsonReader reader, JsonTokenType expected)
    {
        if (reader.TokenType != expected)
        {
            throw new UnexpectedLayerTokenException(expected: expected, actual: reader.TokenType);
        }
    }
}

public static class JsonSerializerOptionsExtensions
{
    public static JsonWriterOptions ToWriterOptions(this JsonSerializerOptions options)
    {
        return new()
        {
            Encoder = options.Encoder,
            IndentCharacter = options.IndentCharacter,
            Indented = options.WriteIndented,
            IndentSize = options.IndentSize,
            MaxDepth = options.MaxDepth,
            NewLine = options.NewLine,
        };
    }

    public static JsonReaderOptions ToReaderOptions(this JsonSerializerOptions options)
    {
        return new()
        {
            AllowTrailingCommas = options.AllowTrailingCommas,
            CommentHandling = options.ReadCommentHandling,
            MaxDepth = options.MaxDepth,
        };
    }
}
