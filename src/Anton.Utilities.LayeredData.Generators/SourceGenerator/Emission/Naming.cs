using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Gives every type identifiers that are unique in the generated namespace.</summary>
internal sealed class Naming
{
    private readonly Dictionary<ISymbol, string> _names = new(SymbolEqualityComparer.Default);

    // They are also file names, which can't differ only in case.
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    public string Of(ITypeSymbol type)
    {
        if (!_names.TryGetValue(key: type, value: out string? ret))
        {
            ret = Unique(ReadableName(type));
            _names.Add(key: type, value: ret);
        }
        return ret;
    }

    public string Unique(string name)
    {
        string ret = name;
        for (int i = 2; !_used.Add(ret); i++)
        {
            ret = $"{name}_{i}";
        }
        return ret;
    }

    private static string ReadableName(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            string elementName = ReadableName(array.ElementType);
            return $"{elementName}Array";
        }

        if (type is not INamedTypeSymbol named)
        {
            return Symbols.ToIdentifier(type.ToDisplayString());
        }

        var arguments = named.TypeArguments.Select(ReadableName);
        string outer = "";
        if (named.ContainingType is { } containingType)
        {
            string outerName = ReadableName(containingType);
            outer = $"{outerName}_";
        }
        return $"{outer}{named.Name}{string.Concat(arguments)}";
    }
}
