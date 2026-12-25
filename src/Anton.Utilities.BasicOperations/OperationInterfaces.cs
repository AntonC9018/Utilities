namespace Anton.Utilities.BasicOperations;

public interface IMerger<T>
{
    /// <summary>
    /// Applies <paramref name="from"/> on top of <paramref name="into"/>. May change
    /// <paramref name="into"/> and return it, but must not change <paramref name="from"/> or let
    /// the result share anything mutable with it.
    /// </summary>
    /// <param name="context">Where to note what changes. The default notes nothing.</param>
    T Merge(
        T from,
        T? into,
        OperationContext context);
}

public interface IBasicOperations<T>
{
    /// <summary>A value that sets nothing, or null when the type has no such value.</summary>
    T? Empty();

    T Copy(T from);

    /// <summary>Takes back everything set in <paramref name="item"/>, which it may change and return.</summary>
    T? Reset(T? item);
}

/// <summary>Tells whether two list items are the same item in different values.</summary>
public interface IKeyEqualityComparer<in T> : IEqualityComparer<T>
{
    /// <summary>What to call the item in messages.</summary>
    string KeyText(T item) => item?.ToString() ?? "";
}

/// <summary>Everything the generator writes for a class with properties.</summary>
public interface IObjectOperations<T> : IMerger<T>, IBasicOperations<T> where T : class
{
    PropertySet<T> Properties { get; }
}

public static class MergerExtensions
{
    public static T Merge<T>(
        this IMerger<T> merger,
        T from,
        T? into)
    {
        return merger.Merge(
            from: from,
            into: into,
            context: default);
    }
}
