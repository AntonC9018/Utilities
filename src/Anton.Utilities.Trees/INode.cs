namespace Anton.Utilities.Trees;

/// <summary>A node that knows its children.</summary>
public interface INode<out TSelf> where TSelf : class, INode<TSelf>
{
    IReadOnlyList<TSelf> ChildNodes { get; }
}
