using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators;

/// <summary>What the classes are called that are generated for a type, next to it.</summary>
internal static class GeneratedNames
{
    public const string OperationsSuffix = "Operations";
    public const string PropertiesSuffix = "Properties";
    public const string EditorSuffix = "Editor";
    public const string EditorExtensionsSuffix = "EditorExtensions";
    public const string MapperSuffix = "Mapper";
    public const string MapperExtensionsSuffix = "MapperExtensions";

    public static readonly ImmutableArray<string> Operations = [OperationsSuffix];

    /// <summary>What only types whose properties merge get.</summary>
    public static readonly ImmutableArray<string> Properties = [PropertiesSuffix, EditorSuffix, EditorExtensionsSuffix];

    public static readonly ImmutableArray<string> Mapper = [MapperSuffix, MapperExtensionsSuffix];

    public static string Of(ITypeSymbol type, string suffix) => $"{Readable(type)}{suffix}";

    /// <summary>An identifier that isn't unique: types of two namespaces can have the same one.</summary>
    public static string Readable(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            string elementName = Readable(array.ElementType);
            return $"{elementName}Array";
        }

        if (type is not INamedTypeSymbol named)
        {
            return Symbols.ToIdentifier(type.ToDisplayString());
        }

        var arguments = named.TypeArguments.Select(Readable);
        string outer = "";
        if (named.ContainingType is { } containingType)
        {
            string outerName = Readable(containingType);
            outer = $"{outerName}_";
        }
        return $"{outer}{named.Name}{string.Concat(arguments)}";
    }
}
