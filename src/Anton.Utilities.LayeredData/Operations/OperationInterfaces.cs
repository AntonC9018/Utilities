namespace Anton.Utilities.LayeredData;

public interface IMerger<T>
{
    /// <summary>
    /// Applies <paramref name="from"/>, the value of a lower layer, to <paramref name="into"/>,
    /// what the layers above it gave. May change <paramref name="into"/> and return it, but must
    /// not change <paramref name="from"/> or let the result share anything mutable with it.
    /// </summary>
    T Merge(T from, T? into);
}

public interface IBasicOperations<T>
{
    /// <summary>A value that sets nothing, or null when the type has no such value.</summary>
    T? Empty();

    T Copy(T from);

    /// <summary>Takes back everything set in <paramref name="item"/>, which it may change and return.</summary>
    T? Reset(T? item);
}

/// <summary>Tells whether two list items are the same item in different layers.</summary>
public interface IKeyEqualityComparer<in T> : IEqualityComparer<T>;
