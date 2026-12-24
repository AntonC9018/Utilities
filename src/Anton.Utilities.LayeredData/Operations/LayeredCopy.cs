using System.ComponentModel;

namespace Anton.Utilities.LayeredData;

/// <summary>
/// Copies for generated code: collections whose items have to be copied too, and objects that must
/// not lose what a derived type adds. Not meant to be called by hand.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LayeredCopy
{
    public static T[] Array<T>(T[] from, Func<T, T> copy)
    {
        return System.Array.ConvertAll(array: from, converter: x => copy(x));
    }

    public static List<T> List<T>(List<T> from, Func<T, T> copy) => from.ConvertAll(x => copy(x));

    public static HashSet<T> HashSet<T>(HashSet<T> from, Func<T, T> copy)
    {
        return new(collection: from.Select(copy), comparer: from.Comparer);
    }

    public static Dictionary<TKey, TValue> Dictionary<TKey, TValue>(
        Dictionary<TKey, TValue> from,
        Func<TValue, TValue> copy)
        where TKey : notnull
    {
        return from.ToDictionary(
            keySelector: x => x.Key,
            elementSelector: x => copy(x.Value),
            comparer: from.Comparer);
    }

    /// <summary>Generated code only knows the properties of the declared type.</summary>
    public static void ThrowIfDerived<T>(object value)
    {
        if (value.GetType() != typeof(T))
        {
            throw new DerivedLayeredValueException(declaredType: typeof(T), actualType: value.GetType());
        }
    }
}
