using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SourceGeneration.Helpers;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes the class with the final values of a config, and the mapper that makes it.</summary>
internal sealed class BuiltEmitter(EmissionContext context)
{
    private const string Collections = "global::System.Collections.Generic";

    public string EmitClass(BuiltModel built)
    {
        var type = built.Source.Type;
        bool isConfig = type.HasAttribute(LayeredDataNames.LayeredData);
        string accessibility = SyntaxFacts.GetText(type.DeclaredAccessibility);
        string bases = isConfig ? $" : {EmissionContext.Runtime}.ILayeredData" : "";
        string header = $"""
            /// <summary>The final values of <see cref="{DocumentationName(type)}"/>.</summary>
            {accessibility} sealed partial class {LayeredTypes.BuiltIdentifier(type)}{bases}
            """;
        return EmissionContext.PartialFile(type: type, header: header, writeBody: writer =>
        {
            foreach (var property in built.Properties)
            {
                var symbol = property.Source.Symbol;
                writer.WriteLine($"/// <inheritdoc cref=\"{DocumentationName(symbol.ContainingType)}.{symbol.EscapedName()}\"/>");
                writer.WriteLine($"public required {TypeOf(property)} {symbol.EscapedName()} {{ get; init; }}");
                writer.WriteLine();
            }

            if (isConfig)
            {
                writer.WriteLine(ConfigEmitter.RegistrationMethod(context));
            }
        });
    }

    public string EmitMapper(BuiltModel built)
    {
        var type = built.Source.Type;
        string typeName = type.FullName();
        string name = context.MapperName(type);
        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine($"internal sealed class {name}(global::System.IServiceProvider services)");
        writer.WriteLine($"    : {EmissionContext.Runtime}.IDataMapper<{typeName}, {built.FullName}>");
        using (writer.WriteBlock())
        {
            writer.WriteLine("private readonly global::System.IServiceProvider _services = services;");
            WriteValidationAttributes(writer: writer, built: built);
            writer.WriteLine();
            writer.WriteLine($"public {built.FullName} Map({typeName} input)");
            using (writer.WriteBlock())
            {
                writer.WriteLine($"var built = new {built.FullName}");
                using (writer.WriteBlock(";"))
                {
                    for (int i = 0; i < built.Properties.Length; i++)
                    {
                        var property = built.Properties[i];
                        string value = ValueOf(type: typeName, property: property, variable: $"value{i}");
                        writer.WriteLine($"{property.Source.Name} = {value},");
                    }
                }
                WriteValidation(writer: writer, built: built);
                writer.WriteLine("return built;");
            }
        }
        return writer.ToString();
    }

    private static string DocumentationName(INamedTypeSymbol type)
    {
        return type.RuntimeName()
            .Replace(oldChar: '<', newChar: '{')
            .Replace(oldChar: '>', newChar: '}');
    }

    private string TypeOf(BuiltPropertyModel property)
    {
        var source = property.Source;
        string nullable = property.Missing == MissingValue.StaysNull ? "?" : "";
        if (source.Unset == UnsetForm.OptionalWrapper)
        {
            // An optional wrapper has a null of its own.
            var wrapper = source.Wrapper!;
            var shown = property.Missing == MissingValue.StaysNull ? wrapper.Optional! : wrapper.Wrapper;
            return shown.FullName();
        }
        return $"{ValueTypeOf(source)}{nullable}";
    }

    private string ValueTypeOf(PropertyModel property)
    {
        if (property.Collection is { Kind: not CollectionKind.Unsupported } collection)
        {
            return CollectionTypeOf(property: property, collection: collection);
        }

        var result = context.Module.LayeredTypes.BuiltNameOf(property.Value);
        if (result is not null)
        {
            return result;
        }

        return property.Value.FullName();
    }

    private string CollectionTypeOf(PropertyModel property, CollectionModel collection)
    {
        string? built = context.Module.LayeredTypes.BuiltNameOf(collection.Item);
        string item = built ?? collection.Item.DeclaredName();
        string? key = collection.DictionaryKey?.DeclaredName();
        return collection.Kind switch
        {
            _ when built is not null && key is not null => $"{Collections}.IReadOnlyDictionary<{key}, {item}>",
            _ when built is not null => $"{Collections}.IReadOnlyList<{item}>",
            CollectionKind.Array or CollectionKind.List => $"{Collections}.IReadOnlyList<{item}>",
            CollectionKind.HashSet => $"{Collections}.IReadOnlySet<{item}>",
            CollectionKind.Dictionary => $"{Collections}.IReadOnlyDictionary<{key}, {item}>",
            _ => property.Value.FullName(),
        };
    }

    private string ValueOf(string type, BuiltPropertyModel property, string variable)
    {
        var source = property.Source;
        string input = $"input.{source.Name}";
        string? missing = property.Missing switch
        {
            MissingValue.StaysNull => "null",
            MissingValue.UsesDefault => Convert(property: source, value: $"({property.Default})"),
            MissingValue.Error => MissingError(type: type, name: source.Symbol.Name),
            _ => null,
        };
        if (missing is null)
        {
            return Convert(property: source, value: input);
        }

        if (source.Unset != UnsetForm.OptionalWrapper)
        {
            return $"{input} is {{ }} {variable} ? {Convert(property: source, value: variable)} : {missing}";
        }

        if (property.Missing == MissingValue.StaysNull)
        {
            return input;
        }
        return $"{input}.HasValue ? {input}.ValueOrThrow : {missing}";
    }

    private static string MissingError(string type, string name)
    {
        return $"throw new {EmissionContext.Runtime}.LayeredValueMissingException(typeof({type}), \"{name}\")";
    }

    private string Convert(PropertyModel property, string value)
    {
        var types = context.Module.LayeredTypes;
        if (property.Collection is { Kind: not CollectionKind.Unsupported } collection)
        {
            if (collection.Kind == CollectionKind.ImmutableArray)
            {
                value = $"{EmissionContext.Runtime}.LayeredBuild.Created({value})";
            }

            if (types.BuiltNameOf(collection.Item) is null)
            {
                return value;
            }

            string itemMapper = context.Service(kind: "Mapper", type: collection.Item);
            if (collection.DictionaryKey is null)
            {
                return $"{EmissionContext.Runtime}.LayeredBuild.Items({value}, {itemMapper})";
            }

            string comparer = collection.Kind == CollectionKind.Dictionary ? $"{value}.Comparer" : "null";
            return $"{EmissionContext.Runtime}.LayeredBuild.Values({value}, {comparer}, {itemMapper})";
        }

        bool isWrapped = property.Unset == UnsetForm.OptionalWrapper || types.BuiltNameOf(property.Value) is null;
        if (isWrapped)
        {
            return value;
        }
        return $"{context.Service(kind: "Mapper", type: property.Value)}.Map({value})";
    }

    private static string AttributeField(BuiltPropertyModel property, int index)
    {
        return $"{property.Source.Symbol.Name}Validation{index}";
    }

    private static void WriteValidationAttributes(IndentedTextWriter writer, BuiltModel built)
    {
        foreach (var property in built.Properties)
        {
            for (int i = 0; i < property.ValidationAttributes.Length; i++)
            {
                string name = AttributeField(property: property, index: i);
                writer.WriteLine($"private static readonly global::{LayeredDataNames.ValidationAttribute} {name} = {property.ValidationAttributes[i]};");
            }
        }
    }

    private static void WriteValidation(IndentedTextWriter writer, BuiltModel built)
    {
        var validate = built.Source.Roles.Validate;
        bool hasAttributes = built.Properties.Any(x => !x.ValidationAttributes.IsEmpty);
        if (!hasAttributes && validate is null)
        {
            return;
        }

        string type = built.Source.Type.FullName();
        writer.WriteLine($"var validator = new {EmissionContext.Runtime}.LayeredValidator(typeof({type}));");
        foreach (var property in built.Properties)
        {
            for (int i = 0; i < property.ValidationAttributes.Length; i++)
            {
                string attribute = AttributeField(property: property, index: i);
                string value = ValidatedValue(property);
                writer.WriteLine($"validator.Check({attribute}, built, {value}, \"{property.Source.Symbol.Name}\");");
            }
        }

        if (validate is not null && !validate.ReturnsVoid)
        {
            writer.WriteLine($"validator.AddFailures({type}.{validate.EscapedName()}(built));");
        }
        writer.WriteLine("validator.ThrowIfInvalid();");
        if (validate is { ReturnsVoid: true })
        {
            writer.WriteLine($"{type}.{validate.EscapedName()}(built);");
        }
    }

    /// <summary>Attributes know the value inside a wrapper, not the wrapper.</summary>
    private static string ValidatedValue(BuiltPropertyModel property)
    {
        string value = $"built.{property.Source.Name}";
        if (property.Source.Wrapper is null)
        {
            return value;
        }

        if (property.Source.Unset == UnsetForm.OptionalWrapper)
        {
            if (property.Missing == MissingValue.StaysNull)
            {
                return $"({value}.HasValue ? (object?) {value}.Value : null)";
            }
            return $"{value}.Value";
        }

        if (property.Missing == MissingValue.StaysNull)
        {
            return $"{value}?.Value";
        }

        return $"{value}.Value";
    }
}
