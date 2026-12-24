using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SourceGeneration.Helpers;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes the resolver that tells System.Text.Json how to serialize the layers.</summary>
internal sealed class JsonEmitter(EmissionContext context)
{
    public const string ClassName = "JsonResolver";

    private const string Json = "global::System.Text.Json";
    private const string Metadata = Json + ".Serialization.Metadata";
    private const string Services = Metadata + ".JsonMetadataServices";
    private const string Options = Json + ".JsonSerializerOptions";
    private const string Helper = EmissionContext.Runtime + ".LayeredJson";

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
        string name = context.Naming.Of(form.Type);
        return $"{name}Form";
    }

    private void WriteForm(IndentedTextWriter writer, JsonForm form)
    {
        string type = form.Type.FullName();
        writer.WriteLine($"private static {Metadata}.JsonTypeInfo? {MethodName(form)}({Options} options)");
        using (writer.WriteBlock())
        {
            string custom = $"{Helper}.FromOptions<{type}>(options)";
            if (form is JsonOptionsForm)
            {
                writer.WriteLine($"return {custom};");
                return;
            }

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
            return $"{Services}.{method}<{arguments}>(options, new {Metadata}.JsonCollectionInfoValues<{type}> {{ ObjectCreator = {creator} }}{range})";
        }
    }

    private void WriteObject(IndentedTextWriter writer, JsonObjectForm form)
    {
        string type = form.Type.FullName();
        writer.WriteLine($"return {Services}.CreateObjectInfo<{type}>(options, new {Metadata}.JsonObjectInfoValues<{type}>");
        using (writer.WriteBlock(");"))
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
            string created = context.Objects.Create(constructor: constructor, arguments: []);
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
        if (!parameter.HasExplicitDefaultValue)
        {
            return ret;
        }
        return $"{ret}, HasDefaultValue = true, DefaultValue = {DefaultOf(parameter)}";
    }

    private static string DefaultOf(IParameterSymbol parameter)
    {
        string type = parameter.Type.RuntimeName();
        if (parameter.ExplicitDefaultValue is not { } value)
        {
            return $"default({type})";
        }
        return $"({type}) {Expressions.Literal(value)}";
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
            writer.WriteLine($"Getter = static item => (({declaringType}) item).{symbol.EscapedName()},");
            if (property.SerializedName is { } name)
            {
                writer.WriteLine($"JsonPropertyName = {Quote(name)},");
            }
            if (property.IsSet)
            {
                writer.WriteLine($"Setter = static (item, value) => {Setter(symbol)},");
            }
            if (property.IgnoreCondition is { } condition)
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
            writer.WriteLine($"{target}.CustomConverter = new {converter.FullName()}();");
        }
    }

    private string Setter(IPropertySymbol symbol)
    {
        string type = symbol.ContainingType.FullName();
        string target = $"(({type}) item)";
        if (symbol.ContainingType.IsValueType)
        {
            // Changes the boxed struct itself.
            target = $"global::System.Runtime.CompilerServices.Unsafe.Unbox<{type}>(item)";
        }

        string assignment = context.Objects.Assign(
            target: target,
            property: symbol,
            value: "value!");
        return assignment.TrimEnd(';');
    }

    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value: value, quote: true);
}
