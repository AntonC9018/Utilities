using Anton.Utilities.RichText.Markdown;
using static Anton.Utilities.RichText.RichTextFactory;

namespace Anton.Utilities.RichText.Tests;

public sealed class MarkdownConverterTests
{
    [Fact]
    public void FencedCodeBlock_IncludesLanguageAndDoesNotEscapeCode()
    {
        var block = MultilineCode(
            code: "var items = new[] { 1, 2 }; // *not* #escaped_here!",
            language: "csharp");

        var md = block.ToMarkdownString();

        Assert.Equal(
            expected: "```csharp\nvar items = new[] { 1, 2 }; // *not* #escaped_here!\n```\n",
            actual: md);
    }

    [Fact]
    public void FencedCodeBlock_WithoutLanguageUsesPlainFenceAndHandlesInnerTripleBackticks()
    {
        var untagged = MultilineCode("a_b + (c * d)");
        Assert.Equal(
            expected: "```\na_b + (c * d)\n```\n",
            actual: untagged.ToMarkdownString());

        var nestedTicks = MultilineCode(code: "```\nhello\n```", language: "md");
        Assert.Equal(
            expected: "````md\n```\nhello\n```\n````\n",
            actual: nestedTicks.ToMarkdownString());
    }

    [Fact]
    public void InlineCodeAndFormula_DoNotBackslashEscapeWhileNormalTextEscapes()
    {
        var doc = Create($"Use {Code("foo_bar(a * b) + [0]")} and {Formula("x_1 + y_2!")} in {Bold("step #1*")} -> see *now*.");
        var md = doc.ToMarkdownString();

        Assert.Equal(
            expected: @"Use `foo_bar(a * b) + [0]` and `x_1 + y_2!` in **step \#1\*** \-\> see \*now\*\.",
            actual: md);
    }

    [Fact]
    public void InlineCodeWithBackticks_UsesDoubleBacktickDelimiterWithoutEscaping()
    {
        var code = Code("a`b");
        Assert.Equal(expected: "``a`b``", actual: code.ToMarkdownString());

        var edgeTick = Code("`x`");
        Assert.Equal(expected: "`` `x` ``", actual: edgeTick.ToMarkdownString());
    }

    [Fact]
    public void Href_RendersMarkdownLink()
    {
        var link = Href("https://example.com/a(b)")
            .Text($"read {Code("api_v1")}");
        Assert.Equal(
            expected: "[read `api_v1`](<https://example.com/a(b)>)",
            actual: link.ToMarkdownString());
    }

    [Fact]
    public void MarkdownEscapesEntitiesAndKeepsBoundaryWhitespaceOutsideEmphasis()
    {
        var doc = Create($"{Text("&copy;")} {Bold(" word ")} {Italic(" word ")} {Caps(" word ")}");

        Assert.Equal(
            expected: @"\&copy;  **word**   *word*   **word** ",
            actual: doc.ToMarkdownString());
    }

    [Fact]
    public void PlainAndStyledTextEscapesRawHtmlDelimiters()
    {
        var content = Create($"{Text("<script>alert(1)</script>")} {Bold("<b>text</b>")}");

        Assert.Equal(
            expected: @"\<script\>alert\(1\)\</script\> **\<b\>text\</b\>**",
            actual: content.ToMarkdownString());
    }

    [Fact]
    public void AdjacentCodeRunsMergeAndEmptyCodeIsOmitted()
    {
        var doc = Create($"{Code("a")}{Code("b")}{Code("")}");

        Assert.Equal(expected: "`ab`", actual: doc.ToMarkdownString());
    }

    [Fact]
    public void CodeWithBoundarySpacesUsesPadding()
    {
        Assert.Equal(expected: "`  x  `", actual: Code(" x ").ToMarkdownString());
    }

    [Fact]
    public void LinkDestinationPreservesEscaping()
    {
        var link = Href("https://example.com/a%20b?q=1&x=2").Text("read");

        Assert.Equal(
            expected: "[read](<https://example.com/a%20b?q=1&x=2>)",
            actual: link.ToMarkdownString());
    }

    [Fact]
    public void CodeFenceStartsOnLineBoundaryAndRejectsInvalidLanguage()
    {
        var output = new System.Text.StringBuilder(value: "before");
        MultilineCode(code: "x", language: "csharp").ToMarkdown(output: output);
        Assert.StartsWith(expectedStartString: "before\n```csharp\n", actualString: output.ToString());
        Assert.Throws<ArgumentException>(() => MultilineCode(code: "x", language: "c`sharp"));
        Assert.Throws<ArgumentException>(() => MultilineCode(code: "x", language: "cs\nsharp"));
    }

    [Fact]
    public void CustomNode_CanExtendMarkdownVisitationMap()
    {
        var doc = Create($"See {new TagNode("note")} here");
        var map = MarkdownConverter.CreateVisitationMapBuilder()
            .Override<TagNode>(static next => (node, visitor) =>
            {
                visitor.GetOutput().Append($"#{node.Name}");
                next(node, visitor);
            })
            .Build();

        Assert.Equal(expected: "See #note here", actual: doc.ToMarkdownString(map));
    }

    [Fact]
    public void CustomChildrenOverrideOnRichText_IsRespectedByMarkdownConverter()
    {
        var doc = Create($"original {Bold("ignored")}");
        var replacement = Text("replacement");
        var map = MarkdownConverter.CreateVisitationMapBuilder()
            .Children<RichText>(_ => SingleItemEnumerator.Create(replacement))
            .Build();

        Assert.Equal(expected: "replacement", actual: doc.ToMarkdownString(map));
    }

    [Fact]
    public void AdjacentCodeMerge_StaysAlignedWithSiblingTracking()
    {
        var trailing = Text("c");
        var doc = Create($"{Code("a")}{Code("b")}{trailing}");
        var recorded = new List<IRichTextNode?>();

        var map = MarkdownConverter.CreateVisitationMapBuilder()
            .AddSiblingTracking()
            .Each(next => (node, visitor) =>
            {
                if (node is not RichText)
                {
                    recorded.Add(visitor.Data.GetSibling());
                }

                next(node, visitor);
            })
            .Build();

        var visitor = map.CreateVisitor();
        visitor.AddOutput();
        visitor.Data.AddSiblingTracking();
        visitor.Visit(doc);

        var output = visitor.GetOutput();
        Assert.Equal(expected: "`ab`c", actual: output.ToString());
        Assert.Collection(
            recorded,
            firstSibling => Assert.Same(expected: trailing, actual: firstSibling),
            secondSibling => Assert.Null(secondSibling));
    }

    [Fact]
    public void DefaultRichTextItems_ConvertsAsEmpty()
    {
        var defaultRichText = new RichText
        {
            Items = default,
        };

        Assert.Equal(expected: "", actual: defaultRichText.ToMarkdownString());
    }

    private sealed record TagNode(string Name) : IRichTextNode;
}
