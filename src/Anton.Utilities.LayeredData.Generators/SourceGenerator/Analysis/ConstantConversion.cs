using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Tells whether a constant survives a conversion that C# wants a cast for.</summary>
internal static class ConstantConversion
{
    public static bool KeepsValue(object value, ITypeSymbol target)
    {
        if (target is INamedTypeSymbol { EnumUnderlyingType: { } underlying } enumType)
        {
            bool isKept = KeepsValue(value: value, target: underlying);
            if (isKept && IsDefined(value: value, type: enumType))
            {
                return true;
            }
            return false;
        }

        var clrType = ClrTypeOf(target.SpecialType);
        if (clrType is null || Convert(value: value, type: clrType) is not { } converted)
        {
            return false;
        }

        // Rounding is what the shorter type is for.
        bool isRounded = converted is float or double or decimal;
        if (isRounded)
        {
            if (converted is not float.PositiveInfinity and not float.NegativeInfinity)
            {
                return true;
            }

            return false;
        }

        var original = Convert(value: converted, type: value.GetType());
        if (Equals(objA: value, objB: original))
        {
            return true;
        }

        return false;
    }

    private static bool IsDefined(object value, INamedTypeSymbol type)
    {
        if (type.HasAttribute("System.FlagsAttribute"))
        {
            return true;
        }

        object? number = Convert(value: value, type: typeof(decimal));
        var members = type
            .GetMembers()
            .OfType<IFieldSymbol>()
            .Where(x => x.HasConstantValue)
            .Select(x => Convert(value: x.ConstantValue!, type: typeof(decimal)));
        if (members.Contains(number))
        {
            return true;
        }
        return false;
    }

    private static object? Convert(object value, Type type)
    {
        // Characters only convert to whole numbers.
        object source = value is char character ? (int) character : value;
        try
        {
            if (type == typeof(char))
            {
                int code = System.Convert.ToInt32(value: source, provider: CultureInfo.InvariantCulture);
                return System.Convert.ToChar(code);
            }
            return System.Convert.ChangeType(
                value: source,
                conversionType: type,
                provider: CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is OverflowException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static Type? ClrTypeOf(SpecialType type)
    {
        return type switch
        {
            SpecialType.System_Char => typeof(char),
            SpecialType.System_SByte => typeof(sbyte),
            SpecialType.System_Byte => typeof(byte),
            SpecialType.System_Int16 => typeof(short),
            SpecialType.System_UInt16 => typeof(ushort),
            SpecialType.System_Int32 => typeof(int),
            SpecialType.System_UInt32 => typeof(uint),
            SpecialType.System_Int64 => typeof(long),
            SpecialType.System_UInt64 => typeof(ulong),
            SpecialType.System_Single => typeof(float),
            SpecialType.System_Double => typeof(double),
            SpecialType.System_Decimal => typeof(decimal),
            _ => null,
        };
    }
}
