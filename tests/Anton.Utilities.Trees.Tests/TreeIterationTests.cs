namespace Anton.Utilities.Trees.Tests;

public sealed class TreeIterationTests
{
    [Fact]
    public void MoveNext_SingleLayer_VisitsAllStates()
    {
        var root = new Folder("Root");

        DfsEnumerable<Folder> e = new(root);
        var states = CollectStates(e);

        Assert.Collection(
            states,
            s1 =>
            {
                var expected2 = S(DfsVisitationState.BeforeProcess);
                var actual2 = s1;
                Assert.Equal(expected: expected2, actual: actual2);
            },
            s2 =>
            {
                var expected2 = S(DfsVisitationState.Process);
                var actual2 = s2;
                Assert.Equal(expected: expected2, actual: actual2);
            },
            s3 =>
            {
                var expected2 = S(DfsVisitationState.AfterProcess);
                var actual2 = s3;
                Assert.Equal(expected: expected2, actual: actual2);
            });
        VisitRecord S(DfsVisitationState state) => new("Root", state);
    }

    [Fact]
    public void MoveNext_TwoLevelHierarchy_VisitsInCorrectOrder()
    {
        var child1 = new Folder("Child1");
        var child2 = new Folder("Child2");
        var root = new Folder(
            "Root",
            child1,
            child2);

        DfsEnumerable<Folder> e = new(root);
        var states = CollectStates(e);

        var expected = new VisitRecord[]
        {
            new("Root", DfsVisitationState.BeforeProcess),
            new("Root", DfsVisitationState.Process),
            new("Child1", DfsVisitationState.BeforeProcess),
            new("Child1", DfsVisitationState.Process),
            new("Child1", DfsVisitationState.AfterProcess),
            new("Child2", DfsVisitationState.BeforeProcess),
            new("Child2", DfsVisitationState.Process),
            new("Child2", DfsVisitationState.AfterProcess),
            new("Root", DfsVisitationState.AfterProcess),
        };
        VisitSequence.AssertInOrder(expected: expected, actual: states);
    }

    [Fact]
    public void MoveNext_ThreeLevelHierarchy_VisitsInDepthFirstOrder()
    {
        var grandChild = new Folder("GrandChild");
        var child1 = new Folder("Child1", grandChild);
        var child2 = new Folder("Child2");
        var root = new Folder(
            "Root",
            child1,
            child2);

        DfsEnumerable<Folder> e = new(root);
        var states = CollectStates(e);

        var expected = new VisitRecord[]
        {
            new("Root", DfsVisitationState.BeforeProcess),
            new("Root", DfsVisitationState.Process),
            new("Child1", DfsVisitationState.BeforeProcess),
            new("Child1", DfsVisitationState.Process),
            new("GrandChild", DfsVisitationState.BeforeProcess),
            new("GrandChild", DfsVisitationState.Process),
            new("GrandChild", DfsVisitationState.AfterProcess),
            new("Child1", DfsVisitationState.AfterProcess),
            new("Child2", DfsVisitationState.BeforeProcess),
            new("Child2", DfsVisitationState.Process),
            new("Child2", DfsVisitationState.AfterProcess),
            new("Root", DfsVisitationState.AfterProcess),
        };
        VisitSequence.AssertInOrder(expected: expected, actual: states);
    }

    [Fact]
    public void PreventRecursionOnce_SkipsChildrenOnce()
    {
        var child1 = new Folder("Child1");
        var child2 = new Folder("Child2");
        var root = new Folder(
            "Root",
            child1,
            child2);

        var e = new DfsEnumerable<Folder>(root)
            .AddRecorder(out var recorder);

        foreach (var x in e)
        {
            if (x.Node.Name == "Root" && x.State == DfsVisitationState.Process)
            {
                x.Controller.Action = DfsAction.PreventRecursionOnce;
            }
        }

        var expected = new VisitRecord[]
        {
            new("Root", DfsVisitationState.BeforeProcess),
            new("Root", DfsVisitationState.Process),
            new("Root", DfsVisitationState.AfterProcess),
        };
        VisitSequence.AssertInOrder(expected: expected, actual: recorder.Records);
    }

    [Theory]
    [InlineData(DfsVisitationState.Process)]
    [InlineData(DfsVisitationState.AfterProcess)]
    public void PreventRecursionOnce_OnNodeWithoutChildren_KeepsTheNodesNextToIt(DfsVisitationState state)
    {
        DfsEnumerable<Folder> e = new(LeafBeforeSubtree());
        var visited = new List<string>();

        foreach (var x in e)
        {
            if (x.State == DfsVisitationState.Process)
            {
                visited.Add(x.Node.Name);
            }
            if (x.Node.Name == "A" && x.State == state)
            {
                x.Controller.Action = DfsAction.PreventRecursionOnce;
            }
        }

        Assert.Equal(expected: ["Root", "A", "B", "C"], actual: visited);
    }

    [Theory]
    [InlineData(DfsVisitationState.BeforeProcess)]
    [InlineData(DfsVisitationState.Process)]
    [InlineData(DfsVisitationState.AfterProcess)]
    public void SkipCurrentChildren_EndsAtTheSameNode(DfsVisitationState state)
    {
        DfsEnumerable<Folder> e = new(LeafBeforeSubtree());
        using var enumerator = e.GetEnumerator();
        while (enumerator.MoveNext())
        {
            if (enumerator.Current.Node.Name == "A" && enumerator.Current.State == state)
            {
                break;
            }
        }

        Assert.True(enumerator.SkipCurrentChildren());

        Assert.Equal(expected: "A", actual: enumerator.Current.Node.Name);
        Assert.Equal(expected: DfsVisitationState.AfterProcess, actual: enumerator.Current.State);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(expected: "B", actual: enumerator.Current.Node.Name);
    }

    private static Folder LeafBeforeSubtree()
    {
        var subtree = new Folder("B", new Folder("C"));
        return new(
            "Root",
            new Folder("A"),
            subtree);
    }

    [Fact]
    public void KeepPreventingRecursion_SkipsAllSubsequentChildren()
    {
        var grandChild = new Folder("GrandChild");
        var firstChild = new Folder("Child1", grandChild);
        var secondChild = new Folder("Child2");
        var root = new Folder(
            "Root",
            firstChild,
            secondChild);

        var e = new DfsEnumerable<Folder>(root)
            .AddRecorder(out var recorder);

        foreach (var x in e)
        {
            if (x.Node.Name == "Child1" && x.State == DfsVisitationState.BeforeProcess)
            {
                x.Controller.Action = DfsAction.KeepPreventingRecursion;
            }
        }

        var expected = new VisitRecord[]
        {
            new("Root", DfsVisitationState.BeforeProcess),
            new("Root", DfsVisitationState.Process),
            new("Child1", DfsVisitationState.BeforeProcess),
            new("Root", DfsVisitationState.AfterProcess),
        };
        VisitSequence.AssertInOrder(expected: expected, actual: recorder.Records);
    }

    [Fact]
    public void MultipleChildren_AllVisited()
    {
        var children = Enumerable.Range(start: 1, count: 5)
            .Select(i =>
            {
                return new Folder($"Child{i}");
            })
            .ToArray();
        var root = new Folder("Root", children);
        var enumerable = new DfsEnumerable<Folder>(root);

        var visited = new HashSet<string>();
        foreach (var x in enumerable)
        {
            visited.Add(x.Node.Name);
        }

        Assert.Equal(expected: 6, actual: visited.Count); // Root + 5 children
        for (int i = 1; i <= 5; i++)
        {
            string expected2 = $"Child{i}";
            var set = visited;
            Assert.Contains(expected2, set);
        }
    }

    [Fact]
    public void SkipCurrentChildren_WhenNoChildrenExist_CompletesNormally()
    {
        var leaf = new Folder("Leaf");

        using var enumerator = new DfsEnumerable<Folder>(leaf).GetEnumerator();

        enumerator.MoveNext(); // BeforeProcess
        enumerator.MoveNext(); // Process
        var result = enumerator.SkipCurrentChildren();

        Assert.True(result);
        Assert.Equal(expected: DfsVisitationState.AfterProcess, actual: enumerator.Current.State);
    }

    private List<VisitRecord> CollectStates(DfsEnumerable<Folder> e)
    {
        var x = e.AddContext(RecorderContext.Key, () => new())
            .Last();
        return x.Get(RecorderContext.Key).Records;
    }
}

file static class Helper
{
    extension(DfsEnumerable<Folder> c)
    {
        public DfsEnumerable<Folder> AddRecorder(out RecorderContext recorder)
        {
            var ret = new RecorderContext();
            recorder = ret;
            c.AddContext(RecorderContext.Key, () => ret);
            return c;
        }
    }
}

file sealed class RecorderContext : IDfsEnumerationContext<Folder>
{
    public static readonly EnumerationContextKey<RecorderContext> Key = new();

    public readonly List<VisitRecord> Records = new();

    public void Update(DfsEnumerationContext<Folder> v)
    {
        var list = Records;
        VisitRecord item = new(v.Node.Name, v.State);
        list.Add(item);
    }
}

file static class VisitSequence
{
    /// <summary>
    /// Compares the visits to nodes. The enumerator also reports the steps around their children,
    /// which the expected sequences leave out.
    /// </summary>
    public static void AssertInOrder(
        IReadOnlyList<VisitRecord> expected,
        IReadOnlyList<VisitRecord> actual)
    {
        var visits = actual.Where(IsVisit);
        Assert.Equal(expected: expected, actual: visits);
    }

    private static bool IsVisit(VisitRecord record)
    {
        return record.State is not (DfsVisitationState.BeforeChildren
            or DfsVisitationState.ProcessChild
            or DfsVisitationState.AfterChildren);
    }
}

internal readonly record struct VisitRecord(string Name, DfsVisitationState State)
{
    public override string ToString() => $"{Name}-{State}";
}
