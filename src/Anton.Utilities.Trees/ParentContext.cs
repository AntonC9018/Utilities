namespace Anton.Utilities.Trees;

/// <summary>Knows the parent of the current node.</summary>
public sealed class ParentContext<TNode> : IDfsEnumerationContext<TNode> where TNode : class, INode<TNode>
{
    public static readonly EnumerationContextKey<ParentContext<TNode>> Key = new();

    private readonly Stack<TNode> _parents = new();

    public TNode? Parent
    {
        get
        {
            _ = _parents.TryPeek(out var parent);
            return parent;
        }
    }

    public void Update(DfsEnumerationContext<TNode> context)
    {
        switch (context.State)
        {
            case DfsVisitationState.BeforeChildren:
                {
                    _parents.Push(context.Node);
                    break;
                }
            case DfsVisitationState.AfterChildren:
                {
                    _ = _parents.Pop();
                    break;
                }
        }
    }
}

public static class ParentExtensions
{
    public static DfsEnumerable<TNode> AddParent<TNode>(this DfsEnumerable<TNode> enumerable)
        where TNode : class, INode<TNode>
    {
        return enumerable.AddContext(key: ParentContext<TNode>.Key, factory: static () => new());
    }
}
