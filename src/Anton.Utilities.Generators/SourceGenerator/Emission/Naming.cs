using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Gives every type an identifier that is unique in one place.</summary>
internal sealed class Naming
{
    private readonly Dictionary<ISymbol, string> _names = new(SymbolEqualityComparer.Default);

    // They are also file names, which can't differ only in case.
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    public string Of(ITypeSymbol type)
    {
        if (!_names.TryGetValue(key: type, value: out string? ret))
        {
            ret = Unique(GeneratedNames.Readable(type));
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
}
