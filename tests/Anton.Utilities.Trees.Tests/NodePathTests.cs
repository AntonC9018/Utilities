namespace Anton.Utilities.Trees.Tests;

public sealed class NodePathTests
{
    private static readonly Folder Root = new(
        "root",
        new Folder("a", new Folder("c", new Folder("d"))),
        new Folder("b", new Folder("e")));

    [Fact]
    public void EveryStepKnowsItsPath()
    {
        var paths = Root.Dfs(x => x.AddPath())
            .Process()
            .Where(x => x.Node.IsLeaf())
            .Select(x => x.Get(NodePathContext<Folder>.Key).ToPath())
            .Select(x => string.Join(separator: '/', values: x.Nodes));

        Assert.Equal(expected: ["root/a/c/d", "root/b/e"], actual: paths);
    }

    [Fact]
    public void EveryStepKnowsItsParent()
    {
        var parents = Root.Dfs(x => x.AddParent())
            .Process()
            .Select(x => x.Get(ParentContext<Folder>.Key).Parent?.Name);

        Assert.Equal(expected: [null, "root", "a", "c", "root", "b"], actual: parents);
    }

    [Fact]
    public void APathCanEndAtAnyOfItsNodes()
    {
        var a = Root.ChildNodes[0];
        var path = new NodePath<Folder>([Root, a, a.ChildNodes[0]]);

        var slice = path.SliceUntilInclusive(a);

        Assert.Same(expected: Root, actual: slice.Root);
        Assert.Same(expected: a, actual: slice.Leaf);
    }

    [Fact]
    public void ANodeOutsideThePathIsRefused()
    {
        var path = new NodePath<Folder>([Root]);

        Assert.Throws<NodeNotInPathException>(() => path.SliceUntilInclusive(Root.ChildNodes[0]));
    }

    [Fact]
    public void LeavesAndDescendantsAreListedInOrder()
    {
        var leaves = Root.GetLeafNodes()
            .Select(x => x.Name);
        var all = Root.GetDescendantsOrSelf()
            .Select(x => x.Name);
        var withoutRoot = Root.Dfs()
            .Process()
            .SkipNodes(1)
            .Select(x => x.Node.Name);

        Assert.Equal(expected: ["d", "e"], actual: leaves);
        Assert.Equal(expected: ["root", "a", "c", "d", "b", "e"], actual: all);
        Assert.Equal(expected: ["a", "c", "d", "b", "e"], actual: withoutRoot);
    }
}
