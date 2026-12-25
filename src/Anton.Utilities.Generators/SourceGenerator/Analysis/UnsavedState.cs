using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>
/// Finds the part of an object that saving its properties would leave out. What a type keeps
/// private is its own business, unless an attribute says that it is saved.
/// </summary>
internal static class UnsavedState
{
    private const string IncludeAttribute = RuntimeNames.JsonNamespace + ".JsonIncludeAttribute";
    private const string IgnoreAttribute = RuntimeNames.JsonNamespace + ".JsonIgnoreAttribute";

    /// <param name="type">Something that is created and saved, so neither abstract nor an interface.</param>
    /// <param name="saved">The properties that are saved.</param>
    /// <returns>What is wrong, or null when nothing is.</returns>
    public static string? Find(INamedTypeSymbol type, IReadOnlyCollection<IPropertySymbol> saved)
    {
        if (type.AllInterfaces.Any(x => x.SpecialType == SpecialType.System_Collections_IEnumerable))
        {
            return "it is a collection, and only its properties are saved; put [JsonConverter] on it";
        }

        var savedNames = new HashSet<string>(saved.Select(x => x.Name));
        string? ret = type
            .SelfAndBases()
            .SelectMany(x => x.GetMembers())
            .Where(x => !x.IsStatic && !x.HasAttribute(IgnoreAttribute))
            .Where(x => !savedNames.Contains(x.Name))
            .Select(ProblemOf)
            .FirstOrDefault(x => x is not null);
        return ret;
    }

    private static string? ProblemOf(ISymbol member)
    {
        bool isIncluded = member.HasAttribute(IncludeAttribute);
        bool isPublic = member.DeclaredAccessibility == Accessibility.Public;
        if (member is IFieldSymbol { IsImplicitlyDeclared: false } && (isPublic || isIncluded))
        {
            return $"only properties are saved, and '{member.Name}' is a field; make it a property, or put [JsonIgnore] on it";
        }

        if (member is not IPropertySymbol { IsIndexer: false } property)
        {
            return null;
        }

        if (isIncluded)
        {
            return $"[JsonInclude] only works for public properties, and '{member.Name}' isn't one";
        }

        if (isPublic && HoldsValue(property))
        {
            return $"nothing can set '{member.Name}'; add 'init' or a private setter, or put [JsonIgnore] on it";
        }
        return null;
    }

    private static bool HoldsValue(IPropertySymbol property)
    {
        // This can't be told apart from a computed property in a compiled project.
        if (property.DeclaringSyntaxReferences.IsEmpty && !property.OverridesOneAccessor())
        {
            return false;
        }

        if (property.IsComputed())
        {
            return false;
        }
        return true;
    }
}
