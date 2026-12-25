using System.Text;
using System.Text.Json;

namespace Anton.Utilities.Layers.Json;

public readonly record struct PendingConfig(NodeDataKey Key, object Value);

/// <summary>The values read for one layer, before they go into it.</summary>
public sealed class PendingConfigs : List<PendingConfig>;

/// <summary>Writes and reads the values set in layers. Updates are not saved.</summary>
public sealed class LayerSerializer
{
    /// <summary>
    /// The name of the <see cref="JsonSerializerOptions"/> that the registered serializer uses.
    /// </summary>
    public const string OptionsName = "LayeredConfig";

    private const string LayerNameProperty = "$LayerName";

    private readonly JsonSerializerOptions _jsonOptions;
    private readonly Dictionary<NodeDataKey, ConfigJson> _configs;

    /// <param name="modules">The generated modules of all projects with layered data.</param>
    /// <param name="configure">Can add converters, or change how the text looks.</param>
    public LayerSerializer(
        IReadOnlyCollection<LayeredJsonModule> modules,
        Action<JsonSerializerOptions>? configure = null)
        : this(
            jsonOptions: CreateOptions(modules: modules, configure: configure),
            keys: new(modules.SelectMany(x => x.Configs)))
    {
    }

    internal LayerSerializer(JsonSerializerOptions jsonOptions, NodeDataKeyRegistry keys)
    {
        _jsonOptions = jsonOptions;
        _configs = keys.Descriptors.ToDictionary(
            keySelector: x => x.Key,
            elementSelector: x => x.Accept(ConfigJson.Factory.Instance));
    }

    private static JsonSerializerOptions CreateOptions(
        IReadOnlyCollection<LayeredJsonModule> modules,
        Action<JsonSerializerOptions>? configure)
    {
        var ret = new JsonSerializerOptions();
        configure?.Invoke(ret);
        ret.TypeInfoResolverChain.Insert(index: 0, item: new LayeredJsonResolver(modules));
        return ret;
    }

    public async Task SerializeValues(
        IEnumerable<LayerData> layers,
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

    private void WriteConfigs(Utf8JsonWriter writer, LayerData layer)
    {
        // The layers keep no order, and a file should only change where its values do.
        var configs = layer.Configs.OrderBy(
            keySelector: x => x.Key.Value,
            comparer: StringComparer.Ordinal);
        foreach (var config in configs)
        {
            if (config.GetUntypedValue() is not { } value)
            {
                continue;
            }

            writer.WritePropertyName(config.Key.Value);
            var json = Config(config.Key);
            json.Write(
                writer: writer,
                value: value,
                options: _jsonOptions);
        }
    }

    /// <summary>
    /// Reads every layer and puts its values into the one that <paramref name="findLayer"/>
    /// returns, merging them into what it already has. When something can't be read, no layer changes.
    /// </summary>
    public async Task DeserializeValues(
        Stream input,
        Func<Layer?, PendingConfigs, LayerData> findLayer)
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

    private void ReadLayers(ReadOnlySpan<byte> json, Func<Layer?, PendingConfigs, LayerData> findLayer)
    {
        var reader = new Utf8JsonReader(jsonData: json, options: _jsonOptions.ToReaderOptions());
        reader.Read();
        Expect(reader: reader, expected: JsonTokenType.StartArray);
        var layers = new List<PendingLayer>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            Expect(reader: reader, expected: JsonTokenType.StartObject);
            var configs = ReadLayer(reader: ref reader, layer: out var layer);
            layers.Add(new(Layer: layer, Configs: configs));
        }

        // Throws when there is something after the array.
        reader.Read();

        foreach (var layer in layers)
        {
            var target = findLayer(arg1: layer.Layer, arg2: layer.Configs);
            foreach (var config in layer.Configs)
            {
                var configJson = Config(config.Key);
                configJson.MergeInto(layer: target, value: config.Value);
            }
        }
    }

    private readonly record struct PendingLayer(Layer? Layer, PendingConfigs Configs);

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
            if (!_configs.TryGetValue(key: key, value: out var config))
            {
                throw new InvalidConfigKeyException(propertyName);
            }

            if (config.Read(reader: ref reader, options: _jsonOptions) is { } value)
            {
                ret.Add(new(Key: key, Value: value));
            }
        }
        return ret;
    }

    private ConfigJson Config(NodeDataKey key)
    {
        return _configs.GetValueOrDefault(key) ?? throw new NodeDataKeyNotFoundException(key);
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
