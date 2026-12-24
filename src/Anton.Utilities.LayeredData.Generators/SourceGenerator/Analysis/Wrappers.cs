using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>
/// Finds the wrappers of Anton.Utilities.Wrappers by their attribute, because the members that its
/// generator adds aren't visible to this one.
/// </summary>
internal sealed class Wrappers
{
    private readonly Dictionary<IAssemblySymbol, Dictionary<INamedTypeSymbol, INamedTypeSymbol>> _byOptional =
        new(SymbolEqualityComparer.Default);

    public WrapperModel? Find(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named)
        {
            return null;
        }

        if (named.HasAttribute(LayeredDataNames.Wrapper))
        {
            var result1 = Create(wrapper: named, optional: null);
            if (result1 is not null)
            {
                return result1;
            }

            return null;
        }

        // An optional type is an empty record struct in the source.
        if (!named.IsRecord)
        {
            return null;
        }

        var wrappers = WrappersOf(named.ContainingAssembly);
        if (!wrappers.TryGetValue(key: named, value: out var wrapper))
        {
            return null;
        }

        var result = Create(wrapper: wrapper, optional: named);
        if (result is not null)
        {
            return result;
        }

        return null;
    }

    private static WrapperModel? Create(INamedTypeSymbol wrapper, INamedTypeSymbol? optional)
    {
        var value = wrapper
            .GetMembers("Value")
            .OfType<IPropertySymbol>()
            .FirstOrDefault();
        if (value is null)
        {
            return null;
        }

        var attribute = wrapper.FindAttribute(LayeredDataNames.Wrapper)!;
        return new(
            Wrapper: wrapper,
            Optional: optional,
            Value: value.Type,
            HasCustomSentinel: attribute.NamedValue("NullSentinelMember") is string);
    }

    private Dictionary<INamedTypeSymbol, INamedTypeSymbol> WrappersOf(IAssemblySymbol assembly)
    {
        if (_byOptional.TryGetValue(key: assembly, value: out var ret))
        {
            return ret;
        }

        ret = new(SymbolEqualityComparer.Default);
        foreach (var type in assembly.GlobalNamespace.AllTypes())
        {
            var attribute = type.FindAttribute(LayeredDataNames.Wrapper);
            if (attribute?.NamedValue("OptionalType") is INamedTypeSymbol optional)
            {
                ret[optional] = type;
            }
        }
        _byOptional.Add(key: assembly, value: ret);
        return ret;
    }
}
