# Anton.Utilities.Trees

Walks over any tree, depth first. A node type only has to say what its children are:

```csharp
public sealed class Folder : INode<Folder>
{
    public List<Folder> Folders { get; } = [];
    public IReadOnlyList<Folder> ChildNodes => Folders;
}

foreach (var folder in root.GetDescendantsOrSelf()) { }
foreach (var folder in root.GetLeafNodes()) { }
```

`Dfs()` gives every step of the walk, before and after each node and its children. It can also
follow the path to the current node, or only its parent:

```csharp
foreach (var step in root.Dfs().AddPath().Process())
{
    NodePath<Folder> path = step.Get(NodePathContext<Folder>.Key).ToPath();
}
```

`step.Controller.Action`, or `SkipCurrentChildren()` on the enumerator, leaves out the nodes below
the current one. Implement `IDfsEnumerationContext<TNode>` to follow something else along the way.
