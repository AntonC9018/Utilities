using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the class with the final values of a config, and the mapper that makes it.</summary>
internal sealed class BuiltEmitter(EmissionContext context)
{
    private const string Collections = "global::System.Collections.Generic";

    public string EmitClass(BuiltModel built)
    {
        var type = built.Source.Type;
        bool isRead = context.Module.Features.HasScopedConfigs
            && context.Module.Configs.Any(x => x.Type.Is(type));
        string accessibility = SyntaxFacts.GetText(type.DeclaredAccessibility);
        string bases = "";
        if (isRead)
        {
            string readInterface = ConfigEmitter.ReadInterface(built.FullName);
            bases = $" : {readInterface}";
        }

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

            if (isRead)
            {
                string mapper = context.ClassNames.FullName(type: type, suffix: GeneratedNames.MapperSuffix);
                ConfigEmitter.WriteBuiltRead(
                    writer: writer,
                    config: type,
                    built: built.FullName,
                    mapper: $"{mapper}.Instance");
            }
        });
    }

    public string EmitMapper(BuiltModel built)
    {
        var type = built.Source.Type;
        string typeName = type.FullName();
        string name = context.ClassNames.Name(type: type, suffix: GeneratedNames.MapperSuffix);
        string accessibility = context.ClassNames.Accessibility(type);
        using var writer = context.StartFile(type);
        writer.WriteLine();
        writer.WriteLine($"/// <summary>Creates the <see cref=\"{built.FullName}\"/> of a {EmissionContext.Documented(type)}.</summary>");
        writer.WriteLine($"{accessibility} sealed class {name} : {EmissionContext.Building}.IDataMapper<{typeName}, {built.FullName}>");
        using (writer.WriteBlock())
        {
            WriteValidationAttributes(writer: writer, built: built);
            writer.WriteLine($"private {name}()");
            using (writer.WriteBlock())
            {
            }

            writer.WriteLine();
            writer.WriteLine($"public static {name} Instance {{ get; }} = new();");
            writer.WriteLine();
            writer.WriteLine($"public {built.FullName} Map({typeName} input)");
            using (writer.WriteBlock())
            {
                context.RecursiveTypes.WriteStackCheck(writer: writer, type: type);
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

        string extensions = context.ClassNames.Name(type: type, suffix: GeneratedNames.MapperExtensionsSuffix);
        writer.WriteLine();
        writer.WriteLine($"{accessibility} static class {extensions}");
        using (writer.WriteBlock())
        {
            writer.WriteLine("/// <summary>Creates the class with the final values. Throws when one is missing or invalid.</summary>");
            writer.WriteLine($"public static {built.FullName} Build(this {typeName} value) => {name}.Instance.Map(value);");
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

        var mapper = context.Module.LayeredTypes.MapperOf(property.Value);
        if (mapper is null)
        {
            return property.Value.FullName();
        }
        return mapper.BuiltName;
    }

    private string CollectionTypeOf(PropertyModel property, CollectionModel collection)
    {
        string? built = context.Module.LayeredTypes.MapperOf(collection.Item)?.BuiltName;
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
        return $"throw new {EmissionContext.Building}.RequiredValueMissingException(typeof({type}), \"{name}\")";
    }

    private string Convert(PropertyModel property, string value)
    {
        if (property.Collection is { Kind: not CollectionKind.Unsupported } collection)
        {
            if (collection.Kind == CollectionKind.ImmutableArray)
            {
                value = $"{EmissionContext.Building}.BuildHelper.Created({value})";
            }

            if (context.MapperInstance(collection.Item) is not { } itemMapper)
            {
                return value;
            }

            if (collection.DictionaryKey is null)
            {
                return $"{EmissionContext.Building}.BuildHelper.Items({value}, {itemMapper})";
            }

            string comparer = collection.Kind == CollectionKind.Dictionary ? $"{value}.Comparer" : "null";
            return $"{EmissionContext.Building}.BuildHelper.Values({value}, {comparer}, {itemMapper})";
        }

        if (property.Unset == UnsetForm.OptionalWrapper || context.MapperInstance(property.Value) is not { } mapper)
        {
            return value;
        }
        return $"{mapper}.Map({value})";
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
                writer.WriteLine($"private static readonly global::{RuntimeNames.ValidationAttribute} {name} = {property.ValidationAttributes[i]};");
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
        writer.WriteLine($"var validator = new {EmissionContext.Building}.BuiltValidator(typeof({type}));");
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
