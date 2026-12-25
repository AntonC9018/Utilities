using System.Collections.Immutable;

namespace Anton.Utilities.Trees;

/// <summary>The nodes from the root of a tree down to one of its nodes.</summary>
public readonly record struct NodePath<TNode>(ImmutableArray<TNode> Nodes) where TNode : class, INode<TNode>
{
    public TNode Root => Nodes[0];
    public TNode Leaf => Nodes[^1];

    public NodePath<TNode> SliceUntilInclusive(TNode node)
    {
        int index = Nodes.IndexOf(node);
        if (index < 0)
        {
            throw new NodeNotInPathException();
        }
        return new(Nodes[..(index + 1)]);
    }
}

/// <summary>Knows the path to the current node.</summary>
public sealed class NodePathContext<TNode> : IDfsEnumerationContext<TNode> where TNode : class, INode<TNode>
{
    public static readonly EnumerationContextKey<NodePathContext<TNode>> Key = new();

    private readonly ImmutableArray<TNode>.Builder _nodes = ImmutableArray.CreateBuilder<TNode>();

    public IReadOnlyList<TNode> Nodes => _nodes;

    public TNode? Parent
    {
        get
        {
            if (_nodes.Count < 2)
            {
                return null;
            }
            return _nodes[^2];
        }
    }

    public NodePath<TNode> ToPath() => new(_nodes.ToImmutable());

    public void Update(DfsEnumerationContext<TNode> context)
    {
        switch (context.State)
        {
            case DfsVisitationState.Process:
                {
                    _nodes.Add(context.Node);
                    break;
                }
            case DfsVisitationState.AfterProcess:
                {
                    _nodes.Count--;
                    break;
                }
        }
    }
}

public static class NodePathExtensions
{
    public static DfsEnumerable<TNode> AddPath<TNode>(this DfsEnumerable<TNode> enumerable)
        where TNode : class, INode<TNode>
    {
        return enumerable.AddContext(key: NodePathContext<TNode>.Key, factory: static () => new());
    }
}
