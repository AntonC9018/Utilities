using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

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

        if (named.HasAttribute(RuntimeNames.Wrapper))
        {
            var wrapped = Create(wrapper: named, optional: null);
            if (wrapped is null)
            {
                return null;
            }
            return wrapped;
        }

        if (!CanBeOptional(named))
        {
            return null;
        }

        var wrappers = WrappersOf(named.ContainingAssembly);
        if (!wrappers.TryGetValue(key: named, value: out var wrapper))
        {
            return null;
        }

        var result = Create(wrapper: wrapper, optional: named);
        if (result is null)
        {
            return null;
        }
        return result;
    }

    /// <summary>
    /// Looking for the wrapper of a type means going through its whole assembly, so this leaves out
    /// the types that can't have one.
    /// </summary>
    private static bool CanBeOptional(INamedTypeSymbol type)
    {
        // An empty record struct in the source.
        if (type.IsRecord)
        {
            return true;
        }

        // Compiled record structs look like any other struct, but have the generated members.
        var generated = type.GetMembers("ValueOrThrow");
        bool isCompiledWrapper = !generated.IsEmpty;
        return isCompiledWrapper;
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

        var attribute = wrapper.FindAttribute(RuntimeNames.Wrapper)!;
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
            var attribute = type.FindAttribute(RuntimeNames.Wrapper);
            if (attribute?.NamedValue("OptionalType") is INamedTypeSymbol optional)
            {
                ret[optional] = type;
            }
        }
        _byOptional.Add(key: assembly, value: ret);
        return ret;
    }
}
