using System.Collections;

namespace Anton.Utilities.Trees;

/// <summary>Visits a node and everything below it, depth first.</summary>
public readonly struct DfsEnumerable<TNode>(TNode root) : IEnumerable<DfsEnumerationContext<TNode>>
    where TNode : class, INode<TNode>
{
    private readonly record struct ContextFactory(object Key, Func<IDfsEnumerationContext<TNode>> Create);

    private readonly List<ContextFactory> _contextFactories = [];

    /// <summary>Every enumeration gets a context of its own. Adding a key again changes nothing.</summary>
    public DfsEnumerable<TNode> AddContext<T>(EnumerationContextKey<T> key, Func<T> factory)
        where T : class, IDfsEnumerationContext<TNode>
    {
        foreach (var other in _contextFactories)
        {
            if (ReferenceEquals(objA: other.Key, objB: key))
            {
                return this;
            }
        }
        _contextFactories.Add(new(Key: key, Create: factory));
        return this;
    }

    public DfsEnumerator<TNode> GetEnumerator()
    {
        var contexts = new KeyedContext<TNode>[_contextFactories.Count];
        for (int i = 0; i < contexts.Length; i++)
        {
            var (key, create) = _contextFactories[i];
            contexts[i] = new(Key: key, Value: create());
        }
        return new(root: root, contexts: new(contexts));
    }

    IEnumerator<DfsEnumerationContext<TNode>> IEnumerable<DfsEnumerationContext<TNode>>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
