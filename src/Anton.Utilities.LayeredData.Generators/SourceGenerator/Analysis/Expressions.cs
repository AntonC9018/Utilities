using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Writes values that attributes hold as C#.</summary>
internal static class Expressions
{
    public static string Constant(TypedConstant constant)
    {
        if (constant.IsNull)
        {
            return "null";
        }

        switch (constant.Kind)
        {
            case TypedConstantKind.Array:
                {
                    var items = constant.Values.Select(Constant);
                    return $"new {constant.Type!.RuntimeName()} {{ {string.Join(separator: ", ", items)} }}";
                }
            case TypedConstantKind.Type:
                {
                    return $"typeof({((ITypeSymbol) constant.Value!).RuntimeName()})";
                }
            default:
                {
                    // The cast keeps the type where a literal has none, like for enums and bytes.
                    return $"({constant.Type!.RuntimeName()}) ({Literal(constant.Value!)})";
                }
        }
    }

    public static string Literal(object value)
    {
        return SpecialNumber(value) ?? SymbolDisplay.FormatPrimitive(
            obj: value,
            quoteStrings: true,
            useHexadecimalNumbers: false)!;
    }

    public static string NewAttribute(AttributeData attribute)
    {
        string arguments = string.Join(separator: ", ", attribute.ConstructorArguments.Select(Constant));
        string ret = $"new {attribute.AttributeClass!.RuntimeName()}({arguments})";
        if (attribute.NamedArguments.IsEmpty)
        {
            return ret;
        }

        var properties = attribute.NamedArguments.Select(x => $"{x.Key} = {Constant(x.Value)}");
        return $"{ret} {{ {string.Join(separator: ", ", properties)} }}";
    }

    private static string? SpecialNumber(object value)
    {
        return value switch
        {
            double.NaN => "double.NaN",
            double.PositiveInfinity => "double.PositiveInfinity",
            double.NegativeInfinity => "double.NegativeInfinity",
            float.NaN => "float.NaN",
            float.PositiveInfinity => "float.PositiveInfinity",
            float.NegativeInfinity => "float.NegativeInfinity",
            _ => null,
        };
    }
}
