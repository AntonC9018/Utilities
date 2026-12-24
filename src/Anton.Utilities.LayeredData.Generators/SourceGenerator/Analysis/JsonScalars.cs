using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

internal static class JsonScalars
{
    /// <summary>The converter of <c>JsonMetadataServices</c> for a type of the base library.</summary>
    public static string? FindConverter(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte })
        {
            return "ByteArrayConverter";
        }

        string? name = type.SpecialType switch
        {
            SpecialType.System_Boolean => "Boolean",
            SpecialType.System_Byte => "Byte",
            SpecialType.System_SByte => "SByte",
            SpecialType.System_Int16 => "Int16",
            SpecialType.System_Int32 => "Int32",
            SpecialType.System_Int64 => "Int64",
            SpecialType.System_UInt16 => "UInt16",
            SpecialType.System_UInt32 => "UInt32",
            SpecialType.System_UInt64 => "UInt64",
            SpecialType.System_Single => "Single",
            SpecialType.System_Double => "Double",
            SpecialType.System_Decimal => "Decimal",
            SpecialType.System_Char => "Char",
            SpecialType.System_String => "String",
            SpecialType.System_DateTime => "DateTime",
            _ => NameOf(type),
        };
        if (name is null)
        {
            return null;
        }
        return $"{name}Converter";
    }

    private static string? NameOf(ITypeSymbol type)
    {
        return type.ToDisplayString() switch
        {
            "System.DateTimeOffset" => "DateTimeOffset",
            "System.DateOnly" => "DateOnly",
            "System.TimeOnly" => "TimeOnly",
            "System.TimeSpan" => "TimeSpan",
            "System.Guid" => "Guid",
            "System.Uri" => "Uri",
            "System.Version" => "Version",
            "System.Half" => "Half",
            "System.Int128" => "Int128",
            "System.UInt128" => "UInt128",
            "System.Text.Json.JsonElement" => "JsonElement",
            "System.Text.Json.Nodes.JsonNode" => "JsonNode",
            "System.Text.Json.Nodes.JsonObject" => "JsonObject",
            "System.Text.Json.Nodes.JsonArray" => "JsonArray",
            "System.Text.Json.Nodes.JsonValue" => "JsonValue",
            _ => null,
        };
    }
}
