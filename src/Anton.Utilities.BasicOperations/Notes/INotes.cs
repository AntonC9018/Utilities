namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Hears about every change as it is made. Values keep their types, and the paths start at the
/// object that the operation began with.
/// </summary>
/// <remarks>
/// Values can be the very objects that later operations change, so copy what has to be kept.
/// </remarks>
public interface INotes
{
    /// <summary>A value was replaced whole.</summary>
    void Set<T>(
        PropertyPath path,
        T? old,
        T? value);

    /// <summary>A property was left as if nothing had set it.</summary>
    void Reset<T>(PropertyPath path, T? old);

    /// <param name="path">The path of the list, and the item in it.</param>
    void Added<T>(PropertyPath path, T item);

    /// <inheritdoc cref="Added{T}"/>
    void Removed<T>(PropertyPath path, T item);

    /// <summary>A list was emptied on purpose.</summary>
    void Cleared<T>(PropertyPath path, IReadOnlyList<T>? old);

    /// <summary>Handwritten code that says nothing about its changes merged the value.</summary>
    void Merged(PropertyPath path);
}
