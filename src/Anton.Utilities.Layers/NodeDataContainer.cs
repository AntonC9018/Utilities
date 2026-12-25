namespace Anton.Utilities.Layers;

public interface INodeDataContainerVisitor<out TResult>
{
    TResult Visit<T>(NodeDataContainer<T> container) where T : class, INodeData<T>;
}

/// <summary>What one layer does to one config.</summary>
public abstract class NodeDataContainer
{
    private protected NodeDataContainer(NodeDataKey key)
    {
        Key = key;
    }

    public NodeDataKey Key { get; }
    public abstract Type Type { get; }

    /// <summary>Whether the layer does nothing to the config.</summary>
    public abstract bool IsEmpty { get; }

    /// <summary>For code that doesn't know the type of the config.</summary>
    public abstract object? GetUntypedValue();

    public abstract TResult Accept<TResult>(INodeDataContainerVisitor<TResult> visitor);
}

public sealed class NodeDataContainer<T> : NodeDataContainer where T : class, INodeData<T>
{
    internal NodeDataContainer() : base(T.Key.Value)
    {
    }

    public override Type Type => typeof(T);
    public override bool IsEmpty => UpdateActions.Count == 0;

    /// <summary>What the layer does, in this order.</summary>
    public List<IUpdater<T>> UpdateActions { get; } = [];

    private MergeValueUpdater<T>? ValueHolder
    {
        get
        {
            foreach (var updater in UpdateActions)
            {
                if (updater is MergeValueUpdater<T> ret)
                {
                    return ret;
                }
            }
            return null;
        }
    }

    /// <summary>The value that the layer merges into the ones above, when it has one.</summary>
    public T? GetValue() => ValueHolder?.Value;

    public void SetValue(T value)
    {
        if (ValueHolder is { } holder)
        {
            holder.Value = value;
            return;
        }
        UpdateActions.Add(new MergeValueUpdater<T>(value));
    }

    public override object? GetUntypedValue() => GetValue();
    public override TResult Accept<TResult>(INodeDataContainerVisitor<TResult> visitor) => visitor.Visit(this);
}
