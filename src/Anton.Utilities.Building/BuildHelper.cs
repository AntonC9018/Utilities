using System.Collections.Immutable;
using System.ComponentModel;

namespace Anton.Utilities.Building;

/// <summary>What generated mappers are made of. Not meant to be called by hand.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BuildHelper
{
    public static IReadOnlyList<TTo> Items<TFrom, TTo>(
        IEnumerable<TFrom> items,
        IDataMapper<TFrom, TTo> mapper)
    {
        return items.Select(mapper.Map).ToArray();
    }

    /// <summary>An immutable array that nobody created has no items, but fails when it is read.</summary>
    public static ImmutableArray<T> Created<T>(ImmutableArray<T> items) => items.IsDefault ? [] : items;

    public static IReadOnlyDictionary<TKey, TTo> Values<TKey, TFrom, TTo>(
        IEnumerable<KeyValuePair<TKey, TFrom>> items,
        IEqualityComparer<TKey>? keyComparer,
        IDataMapper<TFrom, TTo> mapper)
        where TKey : notnull
    {
        return items.ToDictionary(
            keySelector: x => x.Key,
            elementSelector: x => mapper.Map(x.Value),
            comparer: keyComparer);
    }
}
