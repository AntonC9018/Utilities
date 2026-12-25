namespace Anton.Utilities.Trees.Tests;

/// <summary>A node that knows nothing about layers.</summary>
internal sealed class Folder(string name, params ReadOnlySpan<Folder> children) : INode<Folder>
{
    public string Name { get; } = name;
    public IReadOnlyList<Folder> ChildNodes { get; } = [.. children];

    public override string ToString() => Name;
}
