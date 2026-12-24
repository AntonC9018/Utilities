using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

internal static class Collections
{
    /// <summary>Returns null when the type isn't a collection of the base library.</summary>
    public static CollectionModel? Find(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            // The operations of the base library are for arrays with one dimension.
            var arrayKind = array.IsSZArray ? CollectionKind.Array : CollectionKind.Unsupported;
            return new(
                Kind: arrayKind,
                Item: array.ElementType,
                DictionaryKey: null);
        }

        if (type is not INamedTypeSymbol named || !IsInCollectionNamespace(named))
        {
            return null;
        }

        var kind = KindOf(named);
        var arguments = named.TypeArguments;
        if (arguments.Length == 2)
        {
            return new(
                Kind: kind,
                Item: arguments[1],
                DictionaryKey: arguments[0]);
        }

        if (arguments.Length == 1)
        {
            return new(
                Kind: kind,
                Item: arguments[0],
                DictionaryKey: null);
        }

        // Not generic, so the items are unknown.
        return new(
            Kind: CollectionKind.Unsupported,
            Item: type,
            DictionaryKey: null);
    }

    private static bool IsInCollectionNamespace(INamedTypeSymbol type)
    {
        bool isEnumerable = type.AllInterfaces.Any(IsEnumerable) || IsEnumerable(type);
        string name = type.ContainingNamespace.ToDisplayString();
        if (!isEnumerable)
        {
            return false;
        }
        if (!name.StartsWith("System.Collections", StringComparison.Ordinal))
        {
            return false;
        }
        return true;
    }

    private static bool IsEnumerable(INamedTypeSymbol type)
    {
        return type.SpecialType == SpecialType.System_Collections_IEnumerable;
    }

    private static CollectionKind KindOf(INamedTypeSymbol type)
    {
        return type.ContainingNamespace.ToDisplayString() switch
        {
            "System.Collections.Generic" => type.MetadataName switch
            {
                "List`1" => CollectionKind.List,
                "HashSet`1" => CollectionKind.HashSet,
                "Dictionary`2" => CollectionKind.Dictionary,
                "IReadOnlyList`1" or "IReadOnlyCollection`1" => CollectionKind.ReadOnlySequence,
                "IReadOnlySet`1" => CollectionKind.ReadOnlySet,
                "IReadOnlyDictionary`2" => CollectionKind.ReadOnlyDictionary,
                _ => CollectionKind.Unsupported,
            },
            "System.Collections.Immutable" => type.MetadataName switch
            {
                "ImmutableArray`1" => CollectionKind.ImmutableArray,
                "ImmutableList`1" or "ImmutableHashSet`1" => CollectionKind.ImmutableSequence,
                "ImmutableDictionary`2" => CollectionKind.ImmutableDictionary,
                _ => CollectionKind.Unsupported,
            },
            _ => CollectionKind.Unsupported,
        };
    }
}
