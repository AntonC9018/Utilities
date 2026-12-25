using System.Collections;

namespace Anton.Utilities.BasicOperations;

/// <summary>The properties of a class that take part in its operations, in their order.</summary>
public sealed class PropertySet<TOwner>(params Property<TOwner>[] properties) : IReadOnlyList<Property<TOwner>>
    where TOwner : class
{
    public int Count => properties.Length;
    public Property<TOwner> this[int index] => properties[index];

    /// <summary>
    /// Finds a property by a path like <c>Time.Zone</c>, which can lead into the objects inside.
    /// </summary>
    public Property<TOwner>? Find(ReadOnlySpan<char> path, StringComparison comparison = StringComparison.Ordinal)
    {
        var name = path;
        var rest = ReadOnlySpan<char>.Empty;
        int dot = path.IndexOf('.');
        if (dot >= 0)
        {
            name = path[..dot];
            rest = path[(dot + 1)..];
        }

        foreach (var property in properties)
        {
            if (!name.Equals(other: property.Path.ToString(), comparisonType: comparison))
            {
                continue;
            }

            if (dot < 0)
            {
                return property;
            }

            var inside = property.FindInside(path: rest, comparison: comparison);
            if (inside is null)
            {
                return null;
            }
            return inside;
        }
        return null;
    }

    public IEnumerator<Property<TOwner>> GetEnumerator() => ((IEnumerable<Property<TOwner>>) properties).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
