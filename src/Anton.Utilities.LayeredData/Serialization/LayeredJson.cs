using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.LayeredData;

/// <summary>What the generated serialization code is made of. Not meant to be called by hand.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LayeredJson
{
    /// <summary>Uses a converter that was added to the options, which wins over the generated form.</summary>
    public static JsonTypeInfo<T>? FromOptions<T>(JsonSerializerOptions options)
    {
        foreach (var converter in options.Converters)
        {
            if (converter.CanConvert(typeof(T)))
            {
                return FromConverter<T>(options: options, converter: converter);
            }
        }
        return null;
    }

    public static JsonTypeInfo<T> FromConverter<T>(JsonSerializerOptions options, JsonConverter converter)
    {
        var created = converter;
        if (converter is JsonConverterFactory factory)
        {
            created = factory.CreateConverter(typeToConvert: typeof(T), options: options)
                ?? throw new NoSerializedFormException(typeof(T));
        }
        return JsonMetadataServices.CreateValueInfo<T>(options: options, converter: created);
    }

    public static JsonTypeInfo<T> Enum<T>(JsonSerializerOptions options)
        where T : struct, Enum
    {
        return FromConverter<T>(options: options, converter: new JsonStringEnumConverter<T>());
    }

    public static JsonTypeInfo<T?> Nullable<T>(JsonSerializerOptions options)
        where T : struct
    {
        var inner = (JsonTypeInfo<T>) options.GetTypeInfo(typeof(T));
        return JsonMetadataServices.CreateValueInfo<T?>(
            options: options,
            converter: JsonMetadataServices.GetNullableConverter(inner));
    }

    /// <summary>Writes the value inside a wrapper, or null when an optional wrapper has none.</summary>
    public static JsonTypeInfo<TWrapper> Wrapper<TWrapper, TValue>(
        JsonSerializerOptions options,
        Func<TWrapper, bool>? hasValue,
        TWrapper empty,
        Func<TWrapper, TValue> unwrap,
        Func<TValue, TWrapper> wrap)
        where TWrapper : struct
    {
        return JsonMetadataServices.CreateValueInfo<TWrapper>(
            options: options,
            converter: new WrapperConverter<TWrapper, TValue>(
                hasValue: hasValue,
                empty: empty,
                unwrap: unwrap,
                wrap: wrap));
    }

    /// <summary>The base library only has a generated form for sets that can be changed.</summary>
    public static JsonTypeInfo<IReadOnlySet<T>> ReadOnlySet<T>(JsonSerializerOptions options)
    {
        return JsonMetadataServices.CreateValueInfo<IReadOnlySet<T>>(
            options: options,
            converter: new ReadOnlySetConverter<T>());
    }

    private sealed class ReadOnlySetConverter<T> : JsonConverter<IReadOnlySet<T>>
    {
        public override IReadOnlySet<T> Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException();
            }

            var itemInfo = ItemInfo(options);
            var ret = new HashSet<T>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                var item = JsonSerializer.Deserialize(reader: ref reader, jsonTypeInfo: itemInfo);
                ret.Add(item!);
            }
            return ret;
        }

        public override void Write(
            Utf8JsonWriter writer,
            IReadOnlySet<T> value,
            JsonSerializerOptions options)
        {
            var itemInfo = ItemInfo(options);
            writer.WriteStartArray();
            foreach (var item in value)
            {
                JsonSerializer.Serialize(
                    writer: writer,
                    value: item,
                    jsonTypeInfo: itemInfo);
            }
            writer.WriteEndArray();
        }

        private static JsonTypeInfo<T> ItemInfo(JsonSerializerOptions options)
        {
            return (JsonTypeInfo<T>) options.GetTypeInfo(typeof(T));
        }
    }

    private sealed class WrapperConverter<TWrapper, TValue>(
        Func<TWrapper, bool>? hasValue,
        TWrapper empty,
        Func<TWrapper, TValue> unwrap,
        Func<TValue, TWrapper> wrap)
        : JsonConverter<TWrapper>
        where TWrapper : struct
    {
        public override TWrapper Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            bool isEmpty = reader.TokenType == JsonTokenType.Null && hasValue is not null;
            if (isEmpty)
            {
                return empty;
            }

            var valueInfo = ValueInfo(options);
            var value = JsonSerializer.Deserialize(reader: ref reader, jsonTypeInfo: valueInfo);
            return wrap(value!);
        }

        public override void Write(
            Utf8JsonWriter writer,
            TWrapper value,
            JsonSerializerOptions options)
        {
            if (hasValue is not null && !hasValue(value))
            {
                writer.WriteNullValue();
                return;
            }

            var inner = unwrap(value);
            var valueInfo = ValueInfo(options);
            JsonSerializer.Serialize(
                writer: writer,
                value: inner,
                jsonTypeInfo: valueInfo);
        }

        public override TWrapper ReadAsPropertyName(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            var converter = (JsonConverter<TValue>) ValueInfo(options).Converter;
            var value = converter.ReadAsPropertyName(
                reader: ref reader,
                typeToConvert: typeof(TValue),
                options: options);
            return wrap(value);
        }

        public override void WriteAsPropertyName(
            Utf8JsonWriter writer,
            TWrapper value,
            JsonSerializerOptions options)
        {
            var converter = (JsonConverter<TValue>) ValueInfo(options).Converter;
            var inner = unwrap(value);
            converter.WriteAsPropertyName(
                writer: writer,
                value: inner!,
                options: options);
        }

        private static JsonTypeInfo<TValue> ValueInfo(JsonSerializerOptions options)
        {
            return (JsonTypeInfo<TValue>) options.GetTypeInfo(typeof(TValue));
        }
    }
}
