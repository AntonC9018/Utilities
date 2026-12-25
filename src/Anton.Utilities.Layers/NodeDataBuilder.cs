using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>Says what one layer does to one config.</summary>
public readonly struct NodeDataBuilder<T>(LayerData layer) where T : class, INodeData<T>
{
    public LayerData Layer { get; } = layer;
    public bool IsNull => Layer is null;

    public NodeDataContainer<T> Enable() => Layer.GetOrAdd<T>();

    /// <summary>The value that the layer merges into the ones above, when it has one.</summary>
    public T? TryGetValue() => Layer.Get<T>()?.GetValue();

    /// <summary>The value that the layer merges into the ones above, which starts empty.</summary>
    public T Value()
    {
        var container = Enable();
        if (container.GetValue() is { } existing)
        {
            return existing;
        }

        var ret = T.Operations.Empty() ?? throw new EmptyValueMissingException(typeof(T));
        container.SetValue(ret);
        return ret;
    }

    public T ConfigureValue(Action<T> configure)
    {
        var ret = Value();
        configure(ret);
        return ret;
    }

    /// <summary>Makes the layer merge a copy of the value, in place of the one it had.</summary>
    public T CopyValue(T value)
    {
        var ret = T.Operations.Copy(value);
        Enable().SetValue(ret);
        return ret;
    }

    /// <summary>
    /// Merges the value into the one the layer has. The layer keeps the value itself when it had
    /// none.
    /// </summary>
    public void MergeValue(T value)
    {
        var container = Enable();
        if (container.GetValue() is { } existing)
        {
            value = T.Operations.Merge(from: value, into: existing);
        }
        container.SetValue(value);
    }

    public void Configure(Action<NodeDataBuilder<T>> configure) => configure(this);

    public void AddUpdate(IUpdater<T> updater) => Enable().UpdateActions.Add(updater);

    /// <summary>The function should note its changes in the context.</summary>
    public void AddUpdate(Func<T, UpdateContext, T?> update) => AddUpdate(new DelegateUpdater<T>(update));

    /// <inheritdoc cref="AddUpdate(Func{T, UpdateContext, T})"/>
    public void AddUpdate(Action<T, UpdateContext> update)
    {
        AddUpdate((value, context) =>
        {
            update(arg1: value, arg2: context);
            return value;
        });
    }

    /// <summary>The notes only say that something changed. An editor also says what.</summary>
    public void AddUpdate(Func<T, T?> update)
    {
        AddUpdate((value, context) =>
        {
            context.Operation.NoteMerged();
            return update(value);
        });
    }

    /// <inheritdoc cref="AddUpdate(Func{T, T})"/>
    public void AddUpdate(Action<T> update)
    {
        AddUpdate((value, context) =>
        {
            context.Operation.NoteMerged();
            update(value);
            return value;
        });
    }

    /// <summary>
    /// Drops what the layers above gave. Updates of the same layer added after it don't run.
    /// </summary>
    public void Remove() => AddUpdate(RemoveValueUpdater<T>.Instance);

    /// <summary>Takes back everything that the layers above set.</summary>
    public void Reset() => AddUpdate(ResetValueUpdater<T>.Instance);

    /// <summary>Takes back what the layers above set the property to.</summary>
    public void Reset(Property<T> property) => AddUpdate(new ResetPropertyUpdater<T>(property));

    /// <summary>Drops all items that the layers above gave the list.</summary>
    public void Clear<TItem>(ListProperty<T, TItem> list) => AddUpdate(new ClearListUpdater<T, TItem>(list));

    /// <summary>Drops the items equal to this one, or with the same key when they have keys.</summary>
    public void RemoveItem<TItem>(ListProperty<T, TItem> list, TItem item)
    {
        var comparer = list.Operations.Comparer;
        RemoveItems(list: list, match: x => comparer.Equals(x: x, y: item));
    }

    /// <summary>Drops the matching items that the layers above gave the list.</summary>
    public void RemoveItems<TItem>(ListProperty<T, TItem> list, Predicate<TItem> match)
    {
        AddUpdate(new RemoveItemsUpdater<T, TItem>(list: list, match: match));
    }
}

public static class NodeDataBuilderExtensions
{
    extension(LayerData layer)
    {
        public NodeDataBuilder<T> Builder<T>() where T : class, INodeData<T> => new(layer);

        /// <param name="key">Only says which config to build.</param>
        public NodeDataBuilder<T> Builder<T>(NodeDataKey<T> key) where T : class, INodeData<T>
        {
            _ = key;
            return layer.Builder<T>();
        }
    }
}
