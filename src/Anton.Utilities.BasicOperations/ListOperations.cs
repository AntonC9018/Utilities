namespace Anton.Utilities.BasicOperations;

/// <summary>What a kind of list does with its items.</summary>
public abstract class ListOperations<T> : IMerger<List<T>>, IBasicOperations<List<T>>
{
    private protected ListOperations()
    {
    }

    /// <summary>Decides which items <c>Remove</c> means.</summary>
    public abstract IEqualityComparer<T> Comparer { get; }

    public List<T> Empty() => [];
    public List<T> Reset(List<T>? item) => [];
    public abstract List<T> Copy(List<T> from);

    public abstract List<T> Merge(
        List<T> from,
        List<T>? into,
        OperationContext context);

    /// <summary>Adds a copy of the item to the list.</summary>
    public abstract void Add(
        List<T> list,
        T item,
        OperationContext context);

    /// <summary>Removes every item that is equal to this one. Returns whether there was one.</summary>
    public bool Remove(
        List<T> list,
        T item,
        OperationContext context)
    {
        bool ret = false;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var current = list[i];
            if (Comparer.Equals(x: current, y: item))
            {
                list.RemoveAt(i);
                context.NoteRemoved(item: current, comparer: Comparer);
                ret = true;
            }
        }
        return ret;
    }

    /// <summary>Returns how many items were removed.</summary>
    public int RemoveAll(
        List<T> list,
        Predicate<T> match,
        OperationContext context)
    {
        if (context.Notes is null)
        {
            return list.RemoveAll(match);
        }

        return RemoveAndNote(
            list: list,
            match: match,
            context: context);
    }

    // Apart from the above, because the delegate is only needed for the notes.
    private int RemoveAndNote(
        List<T> list,
        Predicate<T> match,
        OperationContext context)
    {
        return list.RemoveAll(item =>
        {
            if (!match(item))
            {
                return false;
            }
            context.NoteRemoved(item: item, comparer: Comparer);
            return true;
        });
    }
}

/// <summary>Replaces the list whole.</summary>
/// <param name="copyItem">Copies an item. Null when the items can be shared.</param>
public sealed class PlainListOperations<T>(Func<T, T>? copyItem = null) : ListOperations<T>
{
    public override IEqualityComparer<T> Comparer => EqualityComparer<T>.Default;

    public override List<T> Copy(List<T> from)
    {
        if (copyItem is null)
        {
            return [.. from];
        }
        return CopyHelper.List(from: from, copy: copyItem);
    }

    public override List<T> Merge(
        List<T> from,
        List<T>? into,
        OperationContext context)
    {
        var ret = Copy(from);
        context.NoteSet(old: into, value: ret);
        return ret;
    }

    public override void Add(
        List<T> list,
        T item,
        OperationContext context)
    {
        var added = copyItem is null ? item : copyItem(item);
        list.Add(added);
        context.NoteAdded(item: added, comparer: Comparer);
    }
}
