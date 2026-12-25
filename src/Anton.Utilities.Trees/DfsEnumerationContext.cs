namespace Anton.Utilities.Trees;

/// <summary>One step of the enumeration: a node, and what is happening to it.</summary>
public readonly struct DfsEnumerationContext<TNode> where TNode : class, INode<TNode>
{
    private readonly EnumerationContextCollection<TNode> _contexts;

    internal DfsEnumerationContext(
        TNode node,
        DfsVisitationState state,
        IDfsController controller,
        EnumerationContextCollection<TNode> contexts)
    {
        Node = node;
        State = state;
        Controller = controller;
        _contexts = contexts;
    }

    public TNode Node { get; }
    public DfsVisitationState State { get; }
    public IDfsController Controller { get; }

    public T Get<T>(EnumerationContextKey<T> key) where T : class, IDfsEnumerationContext<TNode> => _contexts.Get(key);
}

/// <summary>Something that follows the enumeration, like the path to the current node.</summary>
public interface IDfsEnumerationContext<TNode> where TNode : class, INode<TNode>
{
    void Update(DfsEnumerationContext<TNode> context);
}

/// <summary>
/// Finds a context that was added to an enumeration. Each key is only equal to itself.
/// </summary>
public sealed class EnumerationContextKey<T> where T : class
{
    public override string ToString() => typeof(T).Name;
}

internal readonly record struct KeyedContext<TNode>(object Key, IDfsEnumerationContext<TNode> Value)
    where TNode : class, INode<TNode>;

internal readonly struct EnumerationContextCollection<TNode>(KeyedContext<TNode>[] items)
    where TNode : class, INode<TNode>
{
    public T Get<T>(EnumerationContextKey<T> key) where T : class, IDfsEnumerationContext<TNode>
    {
        foreach (var item in items)
        {
            if (ReferenceEquals(objA: item.Key, objB: key))
            {
                return (T) item.Value;
            }
        }
        throw new EnumerationContextNotFoundException(key.ToString());
    }

    public void Update(DfsEnumerationContext<TNode> context)
    {
        foreach (var item in items)
        {
            item.Value.Update(context);
        }
    }

    public void Dispose()
    {
        foreach (var item in items)
        {
            // ReSharper disable once SuspiciousTypeConversion.Global
            if (item.Value is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
