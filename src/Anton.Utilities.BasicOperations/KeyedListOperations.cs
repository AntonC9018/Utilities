namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Merges items with equal keys, and appends the rest in their order. When one list repeats a key,
/// its later items merge into the first.
/// </summary>
public sealed class KeyedListOperations<T>(
    IMerger<T> merger,
    IBasicOperations<T> operations,
    IKeyEqualityComparer<T> comparer)
    : ListOperations<T>
    where T : class
{
    public override IKeyEqualityComparer<T> Comparer => comparer;

    public override List<T> Copy(List<T> from)
    {
        var ret = new List<T>(from.Count);
        foreach (var item in from)
        {
            var checkedItem = NotNull(item);
            ret.Add(operations.Copy(checkedItem));
        }
        return ret;
    }

    public override List<T> Merge(
        List<T> from,
        List<T>? into,
        OperationContext context)
    {
        if (ReferenceEquals(objA: from, objB: into))
        {
            return from;
        }

        into ??= [];
        var indices = new Dictionary<T, int>(capacity: into.Count + from.Count, comparer: comparer);
        for (int i = 0; i < into.Count; i++)
        {
            var item = NotNull(into[i]);
            _ = indices.TryAdd(key: item, value: i);
        }

        foreach (var item in from)
        {
            if (indices.TryGetValue(key: NotNull(item), value: out int index))
            {
                into[index] = MergeItem(
                    from: item,
                    into: into[index],
                    context: context);
                continue;
            }

            indices.Add(key: item, value: into.Count);
            Append(list: into, item: item, context: context);
        }
        return into;
    }

    /// <summary>Merges the item into the one with the same key, or appends it.</summary>
    public override void Add(
        List<T> list,
        T item,
        OperationContext context)
    {
        _ = NotNull(item);
        int index = list.FindIndex(x => comparer.Equals(x: NotNull(x), y: item));
        if (index < 0)
        {
            Append(list: list, item: item, context: context);
            return;
        }

        list[index] = MergeItem(
            from: item,
            into: list[index],
            context: context);
    }

    private T MergeItem(
        T from,
        T into,
        OperationContext context)
    {
        return merger.Merge(
            from: from,
            into: into,
            context: context.InItem(item: into, comparer: comparer));
    }

    private void Append(
        List<T> list,
        T item,
        OperationContext context)
    {
        var copy = operations.Copy(item);
        list.Add(copy);
        context.NoteAdded(item: copy, comparer: comparer);
    }

    private static T NotNull(T? item) => item ?? throw new NullItemException(typeof(T));
}
