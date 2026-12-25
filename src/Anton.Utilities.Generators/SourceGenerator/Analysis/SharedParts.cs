using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>
/// Finds what can still change inside a value that nothing copies. Layers would share it, and an
/// update of one config would change the layer.
/// </summary>
internal static class SharedParts
{
    /// <summary>
    /// Returns the type itself when its own properties can change, and null when nothing can.
    /// </summary>
    public static ITypeSymbol? FindMutable(ITypeSymbol type)
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var ret = Find(type: type, seen: seen);
        return ret;
    }

    private static ITypeSymbol? Find(ITypeSymbol type, HashSet<ITypeSymbol> seen)
    {
        type = type.WithoutNullable();
        if (Collections.Find(type) is { } collection)
        {
            if (collection.IsCopied || collection.Kind == CollectionKind.Unsupported)
            {
                return type;
            }

            var part = Find(type: collection.Item, seen: seen);
            return part;
        }

        // Nothing says what is behind an interface or a delegate.
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named)
        {
            return null;
        }

        // An expanding type has the same properties at every depth.
        bool isKnown = LayeredTypes.IsImmutable(named) || named.IsExpanding();
        if (isKnown || !seen.Add(named))
        {
            return null;
        }

        if (named.IsFromSystem())
        {
            // The base library has too many types to look into, but a tuple is only its items.
            var arguments = named.IsValueType ? named.TypeArguments : [];
            var argument = FirstMutable(types: arguments, seen: seen);
            return argument;
        }

        if (named.IsReferenceType && named.SelfAndBases().Any(HasMutableMember))
        {
            return named;
        }

        var parts = named
            .SelfAndBases()
            .SelectMany(x => x.GetMembers())
            .Where(IsPart)
            .Select(TypeOf);
        var ret = FirstMutable(types: parts, seen: seen);
        return ret;
    }

    private static ITypeSymbol? FirstMutable(IEnumerable<ITypeSymbol> types, HashSet<ITypeSymbol> seen)
    {
        return types
            .Select(x => Find(type: x, seen: seen))
            .FirstOrDefault(x => x is not null);
    }

    private static bool HasMutableMember(INamedTypeSymbol type)
    {
        return type
            .GetMembers()
            .Where(IsPart)
            .Any(x => x switch
            {
                IPropertySymbol property => property.SetMethod is
                {
                    IsInitOnly: false,
                    DeclaredAccessibility: Accessibility.Public,
                },
                IFieldSymbol field => !field.IsReadOnly,
                _ => false,
            });
    }

    /// <summary>What a type keeps private is its own business.</summary>
    private static bool IsPart(ISymbol member)
    {
        bool isVisible = member is { IsStatic: false, DeclaredAccessibility: Accessibility.Public };
        if (!isVisible)
        {
            return false;
        }

        return member switch
        {
            IPropertySymbol property => !property.IsIndexer && !property.IsComputed(),
            IFieldSymbol => true,
            _ => false,
        };
    }

    private static ITypeSymbol TypeOf(ISymbol member)
    {
        return member switch
        {
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => throw new UnexpectedModelException(member),
        };
    }
}
