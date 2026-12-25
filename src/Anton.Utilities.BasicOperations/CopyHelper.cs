using System.ComponentModel;

namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Copies for generated code: collections whose items have to be copied too, and objects that must
/// not lose what a derived type adds. Not meant to be called by hand.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class CopyHelper
{
    public static T[] Array<T>(T[] from, Func<T, T> copy)
    {
        var ret = new T[from.Length];
        for (int i = 0; i < ret.Length; i++)
        {
            ret[i] = copy(from[i]);
        }
        return ret;
    }

    public static List<T> List<T>(List<T> from, Func<T, T> copy)
    {
        var ret = new List<T>(from.Count);
        foreach (var item in from)
        {
            ret.Add(copy(item));
        }
        return ret;
    }

    public static HashSet<T> HashSet<T>(HashSet<T> from, Func<T, T> copy)
    {
        var ret = new HashSet<T>(capacity: from.Count, comparer: from.Comparer);
        foreach (var item in from)
        {
            _ = ret.Add(copy(item));
        }
        return ret;
    }

    public static Dictionary<TKey, TValue> Dictionary<TKey, TValue>(
        Dictionary<TKey, TValue> from,
        Func<TValue, TValue> copy)
        where TKey : notnull
    {
        var ret = new Dictionary<TKey, TValue>(capacity: from.Count, comparer: from.Comparer);
        foreach (var (key, value) in from)
        {
            ret.Add(key: key, value: copy(value));
        }
        return ret;
    }

    /// <summary>Generated code only knows the properties of the declared type.</summary>
    public static void ThrowIfDerived<T>(object value)
    {
        if (value.GetType() != typeof(T))
        {
            throw new DerivedValueException(declaredType: typeof(T), actualType: value.GetType());
        }
    }
}
