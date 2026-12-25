using Anton.Utilities.Trees;

namespace Anton.Utilities.Layers;

/// <summary>A layer in a tree. The layers below it apply on top of it.</summary>
public sealed class MutableNode : LayerData, INode<MutableNode>
{
    internal readonly List<MutableNode> _childNodes = [];

    public IReadOnlyList<MutableNode> ChildNodes => _childNodes;
}
