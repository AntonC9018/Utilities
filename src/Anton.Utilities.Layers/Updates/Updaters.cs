using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>Merges a value into what the layers above gave.</summary>
public sealed class MergeValueUpdater<T>(T value) : IUpdater<T> where T : class, INodeData<T>
{
    public T Value { get; set; } = value;

    public T Update(T value, UpdateContext context)
    {
        return T.Operations.Merge(
            from: Value,
            into: value,
            context: context);
    }
}

/// <summary>Runs a function, which notes its changes itself.</summary>
public sealed class DelegateUpdater<T>(Func<T, UpdateContext, T?> update) : IUpdater<T> where T : class, INodeData<T>
{
    public T? Update(T value, UpdateContext context) => update(arg1: value, arg2: context);
}

/// <summary>Drops the config, as if no layer above had set it.</summary>
public sealed class RemoveValueUpdater<T> : IUpdater<T> where T : class, INodeData<T>
{
    private RemoveValueUpdater()
    {
    }

    public static RemoveValueUpdater<T> Instance { get; } = new();

    public T? Update(T value, UpdateContext context)
    {
        context.Operation.NoteSet(old: value, value: null);
        return null;
    }
}

/// <summary>Takes back everything that the layers above set.</summary>
public sealed class ResetValueUpdater<T> : IUpdater<T> where T : class, INodeData<T>
{
    private ResetValueUpdater()
    {
    }

    public static ResetValueUpdater<T> Instance { get; } = new();

    public T? Update(T value, UpdateContext context)
    {
        context.Operation.NoteReset(value);
        return T.Operations.Reset(value);
    }
}

/// <summary>Takes back what the layers above set one property to.</summary>
public sealed class ResetPropertyUpdater<T> : IUpdater<T> where T : class, INodeData<T>
{
    public ResetPropertyUpdater(Property<T> property)
    {
        if (!property.CanReset)
        {
            throw new PropertyNotResettableException(property.ToString());
        }
        Property = property;
    }

    public Property<T> Property { get; }

    public T Update(T value, UpdateContext context)
    {
        Property.Reset(owner: value, context: context);
        return value;
    }
}

/// <summary>Drops all items that the layers above gave a list.</summary>
public sealed class ClearListUpdater<T, TItem>(ListProperty<T, TItem> list) : IUpdater<T>
    where T : class, INodeData<T>
{
    public ListProperty<T, TItem> List { get; } = list;

    public T Update(T value, UpdateContext context)
    {
        List.Clear(owner: value, context: context);
        return value;
    }
}

/// <summary>Drops the matching items that the layers above gave a list.</summary>
public sealed class RemoveItemsUpdater<T, TItem>(ListProperty<T, TItem> list, Predicate<TItem> match) : IUpdater<T>
    where T : class, INodeData<T>
{
    public ListProperty<T, TItem> List { get; } = list;

    public T Update(T value, UpdateContext context)
    {
        _ = List.RemoveAll(
            owner: value,
            match: match,
            context: context);
        return value;
    }
}
