using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.Layers.Json;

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

    /// <summary>
    /// The form of a type that nothing was generated for. The application can add one to the
    /// options. Without it only writing or reading a value fails, so that configs that leave it
    /// unset still work.
    /// </summary>
    /// <returns>
    /// Null when another resolver of the options has a form, so that the serializer goes on to it.
    /// Also null while this method already looks for the same type, because the application may have
    /// wrapped the generated forms, which then ask here again.
    /// </returns>
    public static JsonTypeInfo<T>? FromApplication<T>(JsonSerializerOptions options)
    {
        if (FromOptions<T>(options) is { } ret)
        {
            return ret;
        }

        var outerSearch = Search<T>.Options;
        if (ReferenceEquals(objA: outerSearch, objB: options))
        {
            return null;
        }

        Search<T>.Options = options;
        try
        {
            foreach (var resolver in options.TypeInfoResolverChain)
            {
                if (resolver.GetTypeInfo(type: typeof(T), options: options) is not null)
                {
                    return null;
                }
            }
        }
        finally
        {
            Search<T>.Options = outerSearch;
        }
        return FromConverter<T>(options: options, converter: new UnsupportedConverter<T>());
    }

    /// <summary>The options that the current thread searches for a form of the type.</summary>
    private static class Search<T>
    {
        [ThreadStatic] public static JsonSerializerOptions? Options;
    }

    /// <summary>Reads and writes numbers the way the options say, which a new form doesn't by itself.</summary>
    public static JsonTypeInfo<T> WithNumbersOfOptions<T>(JsonTypeInfo<T> info)
    {
        info.NumberHandling = null;
        return info;
    }

    public static JsonTypeInfo<T> FromConverter<T>(JsonSerializerOptions options, JsonConverter converter)
    {
        var created = Converter<T>(options: options, converter: converter);
        return JsonMetadataServices.CreateValueInfo<T>(options: options, converter: created);
    }

    /// <summary>Asks a factory for the converter it makes.</summary>
    public static JsonConverter Converter<T>(JsonSerializerOptions options, JsonConverter converter)
    {
        if (converter is not JsonConverterFactory factory)
        {
            return converter;
        }

        return factory.CreateConverter(typeToConvert: typeof(T), options: options)
            ?? throw new NoSerializedFormException(typeof(T));
    }

    /// <summary>Lets the converter of a struct also convert its nullable form.</summary>
    public static JsonConverter NullableConverter<T>(JsonSerializerOptions options, JsonConverter converter)
        where T : struct
    {
        if (converter.CanConvert(typeof(T?)))
        {
            return Converter<T?>(options: options, converter: converter);
        }

        var inner = FromConverter<T>(options: options, converter: converter);
        return JsonMetadataServices.GetNullableConverter(inner);
    }

    /// <summary>JSON doesn't say how a dictionary compares, so it stays as the object started.</summary>
    [return: NotNullIfNotNull(nameof(read))]
    public static Dictionary<TKey, TValue>? KeepComparer<TKey, TValue>(
        Dictionary<TKey, TValue>? initial,
        Dictionary<TKey, TValue>? read)
        where TKey : notnull
    {
        if (initial is null || read is null)
        {
            return read;
        }

        if (initial.Comparer.Equals(read.Comparer))
        {
            return read;
        }

        var ret = new Dictionary<TKey, TValue>(capacity: read.Count, comparer: initial.Comparer);
        foreach (var pair in read)
        {
            ret[pair.Key] = pair.Value;
        }
        return ret;
    }

    /// <summary>JSON doesn't say how a set compares, so it stays as the object started.</summary>
    [return: NotNullIfNotNull(nameof(read))]
    public static HashSet<T>? KeepComparer<T>(HashSet<T>? initial, HashSet<T>? read)
    {
        if (initial is null || read is null)
        {
            return read;
        }

        if (initial.Comparer.Equals(read.Comparer))
        {
            return read;
        }
        return new(collection: read, comparer: initial.Comparer);
    }

    /// <summary>An array that nobody created can't be read, so it is written as an empty one.</summary>
    public static ImmutableArray<T> Created<T>(ImmutableArray<T> items) => items.IsDefault ? [] : items;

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

    private sealed class UnsupportedConverter<T> : JsonConverter<T>
    {
        public override T Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            throw new NoSerializedFormException(typeof(T));
        }

        public override void Write(
            Utf8JsonWriter writer,
            T value,
            JsonSerializerOptions options)
        {
            throw new NoSerializedFormException(typeof(T));
        }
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
