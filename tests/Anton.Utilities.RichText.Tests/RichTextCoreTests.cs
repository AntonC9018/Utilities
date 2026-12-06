using static Anton.Utilities.RichText.RichTextFactory;

namespace Anton.Utilities.RichText.Tests;

public sealed class RichTextCoreTests
{
    private static Key<List<IRichTextNode?>> RecordedSiblingKey => new(new("siblingsList"));

    [Fact]
    public void SiblingTest()
    {
        var before = Text("before");
        var bold = Bold("bold");
        var after = Text("after");
        var str = Create($"{before}{bold}{after}");

        var c = new VisitationContextData();
        c.AddSiblingTracking();
        c.Add(RecordedSiblingKey, new());

        var map = RichTextVisitorDefaults.CreateBuilder()
            .AddSiblingTracking()
            .WrapUnhandled()
            .IgnoreUnhandled()
            .Each(static next => (node, visitor) =>
            {
                var sibling = visitor.Data.GetSibling();
                var recorded = visitor.Data.Get(RecordedSiblingKey);
                recorded.Add(sibling);
                next(node, visitor);
            })
            .Build();

        map.CreateVisitor(c).Visit(str);

        var recorded = c.Get(RecordedSiblingKey);
        Assert.Collection(
            recorded,
            n0 => Assert.Null(n0),
            n1 => Assert.Same(expected: bold, actual: n1),
            n2 => Assert.Same(expected: after, actual: n2),
            n3 => Assert.Null(n3));
    }

    [Fact]
    public void SiblingTest_NestedContainersPreserveParentSibling()
    {
        var first = Bold("first");
        var second = Italic("second");
        var inner = Create($"{first}{second}");
        var trailing = Text("trailing");
        var root = Create($"{inner}{trailing}");

        var context = new VisitationContextData();
        context.AddSiblingTracking();
        context.Add(RecordedSiblingKey, new());

        var map = RichTextVisitorDefaults.CreateBuilder()
            .AddSiblingTracking()
            .WrapUnhandled()
            .IgnoreUnhandled()
            .Each(static next => (node, visitor) =>
            {
                visitor.Data.Get(RecordedSiblingKey).Add(visitor.Data.GetSibling());
                next(node, visitor);
            })
            .Build();

        map.CreateVisitor(context).Visit(root);

        var recorded = context.Get(RecordedSiblingKey);
        Assert.Collection(
            recorded,
            n0 => Assert.Null(n0),
            n1 => Assert.Same(expected: trailing, actual: n1),
            n2 => Assert.Same(expected: second, actual: n2),
            n3 => Assert.Null(n3),
            n4 => Assert.Null(n4));
    }

    [Fact]
    public void SiblingTracking_DisposesChildEnumeratorWhenInitialMoveNextThrows()
    {
        using var children = new ThrowingEnumerator();
        var map = RichTextVisitorDefaults.CreateBuilder()
            .Children<RichText>(_ => children)
            .AddSiblingTracking()
            .WrapUnhandled()
            .IgnoreUnhandled()
            .Build();
        var context = new VisitationContextData();
        context.AddSiblingTracking();

        var visitor = map.CreateVisitor(context);
        var root = new RichText
        {
            Items = [Text("root")],
        };
        Assert.Throws<InvalidOperationException>(() => visitor.Visit(root));
        Assert.True(condition: children.Disposed);
    }

    private sealed class ThrowingEnumerator : IEnumerator<IRichTextNode>
    {
        public bool Disposed { get; private set; }

        public IRichTextNode Current => throw new InvalidOperationException();

        object System.Collections.IEnumerator.Current => Current;

        public bool MoveNext() => throw new InvalidOperationException();

        public void Reset() => throw new InvalidOperationException();

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void BuilderAndInterpolatedHandler_ConstructExpectedAst()
    {
        var empty = Create($"");
        Assert.Same(expected: RichText.Empty, actual: empty);

        var single = Create($"plain");
        var plain = Assert.IsType<PlainText>(single);
        Assert.Equal(expected: "plain", actual: plain.Text);

        var singleNode = Create($"{Bold("only")}");
        var bold = Assert.IsType<StyledText>(singleNode);
        Assert.Equal(expected: StyleFlags.Bold, actual: bold.Style);
        Assert.Equal(expected: "only", actual: bold.Text);

        var link = Href("https://example.com")
            .Text($"docs {Italic("v2")}");
        var combined = Create($"Item {42}: {Code("x")} -> {link}");
        var rt = Assert.IsType<RichText>(combined);
        Assert.Equal(expected: 6, actual: rt.Items.Length);
        Assert.Equal(expected: "Item 42: x -> docs v2", actual: rt.ToString());
    }

    [Fact]
    public void DefaultBuilderCanBuildAndAddNodes()
    {
        RichTextBuilder builder = default;
        Assert.Same(expected: RichText.Empty, actual: builder.Build());

        builder.Add(Text("value"));
        Assert.Equal(expected: "value", actual: builder.Build().ToString());
    }

    [Fact]
    public void InterpolatedHandlerSupportsFormatAndAlignment()
    {
        var value = Create($"{12.5m:N2}|{42,5}|{42,-5:N0}");

        Assert.Equal(expected: "12.50|   42|42   ", actual: value.ToString());
    }

    [Fact]
    public void ReentrantGetOrAddFactoryThrowsWithoutDuplicatingTheKey()
    {
        var key = new Key<int>(new("factory"));
        var data = new VisitationContextData();

        int Factory()
        {
            data.Add(key, 1);
            return 2;
        }

        Assert.Throws<InvalidOperationException>(() => data.GetOrAdd(key, Factory));
        Assert.Equal(expected: 1, actual: data.Get(key));
    }

    [Fact]
    public void ReusedVisitorResetsStopActionAtEachRootTraversalAndClear()
    {
        int plainTextVisits = 0;
        var map = RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(next => (node, visitor) =>
            {
                plainTextVisits++;
                visitor.Data.Action = VisitationAction.Stop;
                next(node, visitor);
            })
            .Default<RichText>()
            .Build();
        var visitor = map.CreateVisitor();
        var root = Create($"{Text("one")}{Text("two")}");

        visitor.Visit(root);
        visitor.Visit(root);
        Assert.Equal(expected: 2, actual: plainTextVisits);

        visitor.Data.Action = VisitationAction.Stop;
        visitor.Data.Clear();
        Assert.Equal(expected: VisitationAction.Recurse, actual: visitor.Data.Action);
    }

    [Fact]
    public void MultilineCode_SupportsOptionalLanguageTag()
    {
        var untagged = MultilineCode("echo ok");
        Assert.Null(untagged.Language);
        Assert.Equal(expected: "echo ok", actual: untagged.Code);

        var tagged = MultilineCode(code: "var x = 1;", language: "csharp");
        Assert.Equal(expected: "csharp", actual: tagged.Language);
        Assert.Equal(expected: "var x = 1;", actual: tagged.Code);
    }

    [Fact]
    public void VisitationContextData_ReportsAccurateInvariantViolationMessages()
    {
        var key = new Key<int>(new("SampleKey"));
        var data = new VisitationContextData();

        var getMissing = Assert.Throws<VisitationContextKeyNotFoundException>(() => data.Get(key));
        Assert.Equal(expected: key.Value, actual: getMissing.Key);
        Assert.Equal(expected: VisitationContextKeyOperation.Get, actual: getMissing.Operation);
        Assert.Contains(expectedSubstring: "get", actualString: getMissing.Message);
        Assert.Contains(expectedSubstring: "SampleKey", actualString: getMissing.Message);

        var resetMissing = Assert.Throws<VisitationContextKeyNotFoundException>(() => data.Reset(key, 10));
        Assert.Equal(expected: key.Value, actual: resetMissing.Key);
        Assert.Equal(expected: VisitationContextKeyOperation.Reset, actual: resetMissing.Operation);
        Assert.Contains(expectedSubstring: "reset", actualString: resetMissing.Message);
        Assert.Contains(expectedSubstring: "SampleKey", actualString: resetMissing.Message);

        data.Add(key, 1);
        var addDuplicate = Assert.Throws<VisitationContextKeyAlreadyAddedException>(() => data.Add(key, 2));
        Assert.Equal(expected: key.Value, actual: addDuplicate.Key);
        Assert.Contains(expectedSubstring: "already been added", actualString: addDuplicate.Message);
        Assert.Contains(expectedSubstring: "SampleKey", actualString: addDuplicate.Message);
    }

    [Fact]
    public void VisitationMapBuilder_CopyDoesNotShareMutableHandlers()
    {
        var original = RichTextVisitorDefaults.CreateBuilder()
            .Override<Href>(next => (node, visitor) =>
            {
                visitor.GetOutput().Append("orig:");
                next(node, visitor);
            })
            .DefaultDoNothing<PlainText>();

        var copied = original.Copy()
            .Override<Href>(next => (node, visitor) =>
            {
                visitor.GetOutput().Append("copy:");
                next(node, visitor);
            });

        var origMap = original.Build();
        var copyMap = copied.Build();

        var link = Href("https://example.com")
            .Text("x");

        var origVisitor = origMap.CreateVisitor();
        origVisitor.AddOutput();
        origVisitor.Visit(link);

        var copyVisitor = copyMap.CreateVisitor();
        copyVisitor.AddOutput();
        copyVisitor.Visit(link);

        Assert.Equal(expected: "orig:", actual: origVisitor.GetOutput().ToString());
        Assert.Equal(expected: "copy:orig:", actual: copyVisitor.GetOutput().ToString());
    }

    [Fact]
    public void NullNodeAndInvalidUrl_ThrowStandardArgumentExceptions()
    {
        var map = RichTextVisitorDefaults.CreateBuilder()
            .Build();
        var visitor = map.CreateVisitor();

        Assert.Throws<ArgumentNullException>(() => visitor.Visit(null!));

        Assert.Throws<ArgumentNullException>(() => Bold(null!));
        Assert.Throws<ArgumentNullException>(() => Text(null!));
        Assert.Throws<ArgumentNullException>(() => MultilineCode(null!));

        var badUrl = Assert.Throws<InvalidRichTextUrlException>(() => Href("not-a-valid-url")
            .Text("link"));
        Assert.Equal(expected: "not-a-valid-url", actual: badUrl.Url);
    }

    [Fact]
    public void VisitationMap_DispatchesBuiltInAndCustomNodesAndRejectsUnhandled()
    {
        int plainCount = 0;
        int styledCount = 0;
        int hrefCount = 0;
        int richTextCount = 0;
        int codeBlockCount = 0;
        int customCount = 0;

        var map = RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(next => (node, visitor) =>
            {
                plainCount++;
                next(node, visitor);
            })
            .Override<StyledText>(next => (node, visitor) =>
            {
                styledCount++;
                next(node, visitor);
            })
            .Override<Href>(next => (node, visitor) =>
            {
                hrefCount++;
                next(node, visitor);
            })
            .Override<RichText>(next => (node, visitor) =>
            {
                richTextCount++;
                next(node, visitor);
            })
            .Override<MultilineCodeBlock>(next => (node, visitor) =>
            {
                codeBlockCount++;
                next(node, visitor);
            })
            .Override<CustomRichTextNode>(next => (node, visitor) =>
            {
                customCount++;
                next(node, visitor);
            })
            .Build();

        var link = Href("https://example.com")
            .Text("c");
        var custom = new CustomRichTextNode();
        var doc = Create($"a{Bold("b")}{link}{MultilineCode("d")}{custom}");
        map.CreateVisitor().Visit(doc);

        Assert.Equal(expected: 2, actual: plainCount);
        Assert.Equal(expected: 1, actual: styledCount);
        Assert.Equal(expected: 1, actual: hrefCount);
        Assert.Equal(expected: 1, actual: richTextCount);
        Assert.Equal(expected: 1, actual: codeBlockCount);
        Assert.Equal(expected: 1, actual: customCount);

        var unknown = new UnregisteredRichTextNode();
        var unknownVisitor = map.CreateVisitor();
        var ex = Assert.Throws<UnhandledRichTextNodeException>(() => unknownVisitor.Visit(unknown));
        Assert.Equal(expected: typeof(UnregisteredRichTextNode), actual: ex.NodeType);
    }

    private sealed class CustomRichTextNode : IRichTextNode;

    private sealed class UnregisteredRichTextNode : IRichTextNode;
}
