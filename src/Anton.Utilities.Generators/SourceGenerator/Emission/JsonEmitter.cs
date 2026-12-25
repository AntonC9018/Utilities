using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the resolver that tells System.Text.Json how to serialize the layers.</summary>
internal sealed class JsonEmitter(EmissionContext context)
{
    public const string ClassName = "JsonResolver";

    private const string Json = "global::System.Text.Json";
    private const string Metadata = Json + ".Serialization.Metadata";
    private const string Services = Metadata + ".JsonMetadataServices";
    private const string Options = Json + ".JsonSerializerOptions";
    private const string Helper = EmissionContext.LayersJson + ".LayeredJson";

    public string Emit()
    {
        var forms = context.Module.JsonForms;
        string creator = $"global::System.Func<{Options}, {Metadata}.JsonTypeInfo?>";
        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine($"internal sealed class {ClassName} : {Metadata}.IJsonTypeInfoResolver");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"private static readonly global::System.Collections.Generic.Dictionary<global::System.Type, {creator}> Forms = new()");
            using (writer.WriteBlock(";"))
            {
                foreach (var form in forms)
                {
                    writer.WriteLine($"[typeof({form.Type.RuntimeName()})] = {MethodName(form)},");
                }
            }

            writer.WriteLine();
            writer.WriteLine($"public {Metadata}.JsonTypeInfo? GetTypeInfo(global::System.Type type, {Options} options)");
            using (writer.WriteBlock())
            {
                writer.WriteLine("return Forms.TryGetValue(type, out var create) ? create(options) : null;");
            }

            foreach (var form in forms)
            {
                writer.WriteLine();
                WriteForm(writer: writer, form: form);
            }
        }
        return writer.ToString();
    }

    private string MethodName(JsonForm form)
    {
        string name = context.FileNames.Of(form.Type);
        return $"{name}Form";
    }

    private void WriteForm(IndentedTextWriter writer, JsonForm form)
    {
        string type = form.Type.FullName();
        writer.WriteLine($"private static {Metadata}.JsonTypeInfo? {MethodName(form)}({Options} options)");
        using (writer.WriteBlock())
        {
            if (form is JsonOptionsForm)
            {
                writer.WriteLine($"return {Helper}.FromApplication<{type}>(options);");
                return;
            }

            string custom = $"{Helper}.FromOptions<{type}>(options)";

            writer.WriteLine($"if ({custom} is {{ }} custom)");
            using (writer.WriteBlock())
            {
                writer.WriteLine("return custom;");
            }

            if (form is JsonObjectForm objectForm)
            {
                WriteObject(writer: writer, form: objectForm);
                return;
            }
            string expression = CreateExpression(form);
            writer.WriteLine($"return {expression};", isMultiline: true);
        }
    }

    private static string CreateExpression(JsonForm form)
    {
        string type = form.Type.FullName();
        return form switch
        {
            JsonScalarForm x => $"{Services}.CreateValueInfo<{type}>(options, {Services}.{x.Converter})",
            JsonEnumForm => $"{Helper}.Enum<{type}>(options)",
            JsonNullableForm x => $"{Helper}.Nullable<{x.Value.FullName()}>(options)",
            JsonConverterForm x => $"{Helper}.FromConverter<{type}>(options, new {x.Converter.FullName()}())",
            JsonWrapperForm x => WrapperExpression(form: x, type: type),
            JsonCollectionForm x => CollectionExpression(form: x, type: type),
            _ => throw new UnexpectedModelException(form),
        };
    }

    private static string WrapperExpression(JsonWrapperForm form, string type)
    {
        bool isOptional = form.Wrapper.Optional is not null;
        string hasValue = isOptional ? "static x => x.HasValue" : "null";
        string empty = isOptional ? $"{type}.Null" : "default";
        return $"{Helper}.Wrapper<{type}, {form.Wrapper.Value.FullName()}>(options, {hasValue}, {empty}, static x => x.Value, static x => new {type}(x))";
    }

    private static string CollectionExpression(JsonCollectionForm form, string type)
    {
        const string immutable = "global::System.Collections.Immutable";
        var collection = form.Collection;
        string item = collection.Item.DeclaredName();
        string? key = collection.DictionaryKey?.DeclaredName();
        string itemArguments = $"{type}, {item}";
        string entryArguments = $"{type}, {key}, {item}";
        string factory = $"{immutable}.{form.Type.Name}.CreateRange";
        return collection.Kind switch
        {
            CollectionKind.Array => Create(method: "CreateArrayInfo", arguments: item),
            CollectionKind.List => Create(method: "CreateListInfo", arguments: itemArguments, isCreated: true),
            CollectionKind.HashSet => Create(method: "CreateISetInfo", arguments: itemArguments, isCreated: true),
            CollectionKind.Dictionary => Create(method: "CreateDictionaryInfo", arguments: entryArguments, isCreated: true),
            CollectionKind.ReadOnlySequence => Create(method: "CreateIEnumerableInfo", arguments: itemArguments),
            CollectionKind.ReadOnlySet => $"{Helper}.ReadOnlySet<{item}>(options)",
            CollectionKind.ReadOnlyDictionary => Create(method: "CreateIReadOnlyDictionaryInfo", arguments: entryArguments),
            CollectionKind.ImmutableArray or CollectionKind.ImmutableSequence => Create(
                method: "CreateImmutableEnumerableInfo",
                arguments: itemArguments,
                createRange: $"{factory}<{item}>"),
            CollectionKind.ImmutableDictionary => Create(
                method: "CreateImmutableDictionaryInfo",
                arguments: entryArguments,
                createRange: $"{factory}<{key}, {item}>"),
            _ => throw new UnexpectedModelException(collection),
        };

        string Create(
            string method,
            string arguments,
            bool isCreated = false,
            string? createRange = null)
        {
            string creator = isCreated ? $"static () => new {type}()" : "null";
            string range = createRange is null ? "" : $", {createRange}";
            return $"{Helper}.WithNumbersOfOptions({Services}.{method}<{arguments}>(options, new {Metadata}.JsonCollectionInfoValues<{type}> {{ ObjectCreator = {creator} }}{range}))";
        }
    }

    private void WriteObject(IndentedTextWriter writer, JsonObjectForm form)
    {
        string type = form.Type.FullName();
        writer.WriteLine($"return {Helper}.WithNumbersOfOptions({Services}.CreateObjectInfo<{type}>(options, new {Metadata}.JsonObjectInfoValues<{type}>");
        using (writer.WriteBlock("));"))
        {
            WriteConstructor(writer: writer, form: form);
            writer.WriteLine("PropertyMetadataInitializer = _ =>");
            using (writer.WriteBlock(","))
            {
                writer.WriteLine($"var properties = new {Metadata}.JsonPropertyInfo[{form.Properties.Length}];");
                for (int i = 0; i < form.Properties.Length; i++)
                {
                    WriteProperty(
                        writer: writer,
                        form: form,
                        property: form.Properties[i],
                        target: $"properties[{i}]");
                }
                writer.WriteLine("return properties;");
            }
        }
    }

    private void WriteConstructor(IndentedTextWriter writer, JsonObjectForm form)
    {
        if (form.Constructor is not { } constructor)
        {
            return;
        }

        if (constructor.Parameters.IsEmpty)
        {
            string created = context.Objects.CreateEmpty(constructor);
            writer.WriteLine($"ObjectCreator = static () => {created},");
            return;
        }

        var arguments = constructor.Parameters.Select((x, i) => $"({x.Type.DeclaredName()}) arguments[{i}]!");
        string creation = context.Objects.Create(constructor: constructor, arguments: arguments);
        writer.WriteLine($"ObjectWithParameterizedConstructorCreator = static arguments => {creation},");
        writer.WriteLine($"ConstructorParameterMetadataInitializer = static () => new {Metadata}.JsonParameterInfoValues[]");
        using (writer.WriteBlock(","))
        {
            foreach (var parameter in constructor.Parameters)
            {
                writer.WriteLine($"new() {{ {ParameterValues(parameter)} }},");
            }
        }
    }

    private static string ParameterValues(IParameterSymbol parameter)
    {
        string type = parameter.Type.RuntimeName();
        string name = SymbolDisplay.FormatLiteral(value: parameter.Name, quote: true);
        bool isNullable = parameter.NullableAnnotation != NullableAnnotation.NotAnnotated;
        string isNullableText = isNullable ? "true" : "false";
        string ret = $"Name = {name}, ParameterType = typeof({type}), Position = {parameter.Ordinal}, IsNullable = {isNullableText}";
        if (parameter.HasExplicitDefaultValue || AcceptsNull(parameter))
        {
            return $"{ret}, HasDefaultValue = true, DefaultValue = {DefaultOf(parameter)}";
        }
        return ret;
    }

    private static bool AcceptsNull(IParameterSymbol parameter)
    {
        if (parameter.Type.TryGetNullableValue(out _))
        {
            return true;
        }
        if (parameter.Type.IsValueType)
        {
            return false;
        }
        if (parameter.NullableAnnotation == NullableAnnotation.NotAnnotated)
        {
            return false;
        }
        return true;
    }

    /// <summary>Whether the constructor gets null for a value that isn't in the JSON.</summary>
    private static bool IsNullWhenLeftOut(IParameterSymbol parameter)
    {
        bool hasOtherDefault = parameter is { HasExplicitDefaultValue: true, ExplicitDefaultValue: not null };
        return !hasOtherDefault && AcceptsNull(parameter);
    }

    private static string DefaultOf(IParameterSymbol parameter)
    {
        string type = parameter.Type.RuntimeName();
        if (parameter is not { HasExplicitDefaultValue: true, ExplicitDefaultValue: { } value })
        {
            return $"default({type})";
        }
        return $"({type}) ({Expressions.Literal(value)})";
    }

    private void WriteProperty(
        IndentedTextWriter writer,
        JsonObjectForm form,
        JsonPropertyModel property,
        string target)
    {
        var symbol = property.Symbol;
        string type = symbol.Type.DeclaredName();
        string declaringType = symbol.ContainingType.FullName();
        writer.WriteLine($"{target} = {Services}.CreatePropertyInfo<{type}>(options, new {Metadata}.JsonPropertyInfoValues<{type}>");
        using (writer.WriteBlock(");"))
        {
            writer.WriteLine("IsProperty = true,");
            writer.WriteLine("IsPublic = true,");
            writer.WriteLine($"DeclaringType = typeof({symbol.ContainingType.RuntimeName()}),");
            writer.WriteLine($"PropertyName = {Quote(symbol.Name)},");
            writer.WriteLine($"Getter = static item => {Getter(property: property, declaringType: declaringType)},");
            if (property.SerializedName is { } name)
            {
                writer.WriteLine($"JsonPropertyName = {Quote(name)},");
            }
            if (property.IsSet)
            {
                writer.WriteLine($"Setter = static (item, value) => {Setter(property)},");
            }
            if (IgnoreConditionOf(property) is { } condition)
            {
                writer.WriteLine($"IgnoreCondition = {Json}.Serialization.JsonIgnoreCondition.{condition},");
            }
        }

        WriteDetails(
            writer: writer,
            form: form,
            property: property,
            target: target);
    }

    private static void WriteDetails(
        IndentedTextWriter writer,
        JsonObjectForm form,
        JsonPropertyModel property,
        string target)
    {
        if (property.IsRequired && property.IsSet && form.Constructor is not null)
        {
            writer.WriteLine($"{target}.IsRequired = true;");
        }
        if (property.Order is { } order)
        {
            writer.WriteLine($"{target}.Order = {order};");
        }
        if (property.Converter is { } converter)
        {
            string method = "Converter";
            var type = property.Symbol.Type;
            if (type.TryGetNullableValue(out var value))
            {
                method = "NullableConverter";
                type = value;
            }
            writer.WriteLine($"{target}.CustomConverter = {Helper}.{method}<{type.DeclaredName()}>(options, new {converter.FullName()}());");
        }
        if (LeavesOut(property) && IsSetExpression(property) is { } isSet)
        {
            writer.WriteLine($"{target}.ShouldSerialize = static (_, value) => {isSet};");
        }
    }

    /// <summary>Whether to write nothing when the layer doesn't set the property.</summary>
    private static bool LeavesOut(JsonPropertyModel property)
    {
        return property.IgnoreCondition is null && !IsNeeded(property);
    }

    /// <summary>Whether reading an object without the property fails, or gives another value.</summary>
    private static bool IsNeeded(JsonPropertyModel property)
    {
        if (property.IsRequired)
        {
            return true;
        }
        if (property.Parameter is not { } parameter)
        {
            return false;
        }
        if (IsNullWhenLeftOut(parameter))
        {
            return false;
        }
        return true;
    }

    private static string? IgnoreConditionOf(JsonPropertyModel property)
    {
        if (property.IgnoreCondition is { } ret)
        {
            return ret;
        }
        if (IsNeeded(property))
        {
            return "Never";
        }
        if (property.Unset == UnsetForm.Null)
        {
            return "WhenWritingNull";
        }
        return null;
    }

    private static string? IsSetExpression(JsonPropertyModel property)
    {
        string type = property.Symbol.Type.FullName();
        return property.Unset switch
        {
            UnsetForm.OptionalWrapper => $"value is {type} {{ HasValue: true }}",
            UnsetForm.EmptyCollection => $"value is {type} {{ {OperationsEmitter.HasItems(property.Collection!)} }}",
            _ => null,
        };
    }

    private static string Getter(JsonPropertyModel property, string declaringType)
    {
        string ret = $"(({declaringType}) item).{property.Symbol.EscapedName()}";
        if (property.Collection?.Kind != CollectionKind.ImmutableArray)
        {
            return ret;
        }
        return $"{EmissionContext.LayersJson}.LayeredJson.Created({ret})";
    }

    private string Setter(JsonPropertyModel property)
    {
        var symbol = property.Symbol;
        string type = symbol.ContainingType.FullName();
        string target = $"(({type}) item)";
        if (symbol.ContainingType.IsValueType)
        {
            // Changes the boxed struct itself.
            target = $"global::System.Runtime.CompilerServices.Unsafe.Unbox<{type}>(item)";
        }

        bool hasComparer = property.Collection?.Kind is CollectionKind.HashSet or CollectionKind.Dictionary;
        string value = hasComparer
            ? $"{Helper}.KeepComparer({target}.{symbol.EscapedName()}, value)!"
            : "value!";
        string assignment = context.Objects.Assign(
            target: target,
            property: symbol,
            value: value);
        return assignment.TrimEnd(';');
    }

    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value: value, quote: true);
}
