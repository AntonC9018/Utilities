using Anton.Utilities.RichText.Html;
using Anton.Utilities.RichText.Html.Moodle;
using static Anton.Utilities.RichText.RichTextFactory;

namespace Anton.Utilities.RichText.Tests;

public sealed class HtmlConverterTests
{
    [Fact]
    public void TestBold()
    {
        var str = Create($"Pick the {Bold("correct")} answer for the {Italic("left")} case.");
        var result = str.ToHtmlString();
        Assert.Equal(
            expected: "Pick the <b>correct</b> answer for the <i>left</i> case.",
            actual: result);
    }

    [Fact]
    public void DefaultVsMoodleOptInSpacing_MatchesExpectedBehavior()
    {
        var str = Create($"Pick {Code("foo <bar>")} or {Bold("baz")}, then {Italic("qux")}!");

        var cleanHtml = str.ToHtmlString();
        Assert.Equal(
            expected: "Pick <code>foo &lt;bar&gt;</code> or <b>baz</b>, then <i>qux</i>!",
            actual: cleanHtml);

        var moodleHtml = str.ToMoodleHtmlString();
        Assert.Equal(
            expected: "Pick <code>foo&#160;&lt;bar&gt;</code> or <b>baz</b>, then <i>qux</i>!",
            actual: moodleHtml);
    }

    [Fact]
    public void MoodleSpacingHonorsExistingWhitespaceAndPunctuationAcrossLinks()
    {
        var punctuationLink = Href("https://example.com").Text("?details");
        var content = Create($"word {Code("x")} {punctuationLink}");
        var linkedCode = Href("https://example.com").Text(Create($"word{Code("x")}"));
        var trailingText = Create($"{linkedCode}after");
        var emptyLink = Href("https://example.com").Text("");
        var contentWithEmptyLink = Create($"{Code("x")}{emptyLink}after");

        Assert.Equal(
            expected: "word <code>x</code> <a href=\"https://example.com/\">?details</a>",
            actual: content.ToMoodleHtmlString());
        Assert.Equal(
            expected: "<a href=\"https://example.com/\">word<code> x </code></a>after",
            actual: trailingText.ToMoodleHtmlString());
        Assert.Equal(
            expected: "<code> x </code><a href=\"https://example.com/\"></a>after",
            actual: contentWithEmptyLink.ToMoodleHtmlString());
    }

    [Fact]
    public void AdjacentStyledText_DoesNotCrashInDefaultOrMoodleMode()
    {
        var adjacent = Create($"{Bold("first")}{Italic("second")}{Code("third")}");
        Assert.Equal(
            expected: "<b>first</b><i>second</i><code>third</code>",
            actual: adjacent.ToHtmlString());

        var adjacentMoodle = adjacent.ToMoodleHtmlString();
        Assert.Equal(
            expected: "<b>first</b><i>second</i><code> third</code>",
            actual: adjacentMoodle);

        var withSeparatorAndEmpty = Create($"{Bold("first")}{Italic(", second")}{Code("")}{Text(".")}");
        Assert.Equal(
            expected: "<b>first</b><i>, second</i><code></code>.",
            actual: withSeparatorAndEmpty.ToHtmlString());

        var withSeparatorMoodle = withSeparatorAndEmpty.ToMoodleHtmlString();
        Assert.Equal(
            expected: "<b>first</b><i>, second</i><code> </code>.",
            actual: withSeparatorMoodle);
    }

    [Fact]
    public void MoodleSpacing_OnlyChangesInlineCodeAndFormulaRuns()
    {
        var content = Create($"plain text {Bold("bold text")} {Formula("x y")} {MultilineCode("fn main")}");

        var html = content.ToMoodleHtmlString();

        Assert.Equal(
            expected: "plain text <b>bold text</b> <code>x&#160;y</code> <pre><code>fn main</code></pre>",
            actual: html);
    }

    [Fact]
    public void HrefAndMultilineCodeBlock_RenderCleanHtmlByDefault()
    {
        var link = Href("https://example.com/?a=1&b=2")
            .Text($"see {Bold("docs")}");
        var codeBlock = MultilineCode(code: "if (x < 1) { }\n", language: "csharp");
        var doc = Create($"{link}\n{codeBlock}");
        var html = doc.ToHtmlString();

        Assert.Equal(
            expected: "<a href=\"https://example.com/?a=1&amp;b=2\">see <b>docs</b></a>\n<pre><code class=\"language-csharp\">if (x &lt; 1) { }\n</code></pre>",
            actual: html);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,unsafe")]
    public void Href_RejectsNonAllowlistedSchemes(string url)
    {
        Assert.Throws<ArgumentException>(() => Href(url).Text("unsafe"));
    }

    [Fact]
    public void Href_AcceptsMailtoAndRejectsRelativeUris()
    {
        Assert.Equal(
            expected: "<a href=\"mailto:user@example.com\">email</a>",
            actual: Href("mailto:user@example.com")
                .Text("email")
                .ToHtmlString());
        Assert.Throws<ArgumentException>(
            () => Href(new Uri("relative", UriKind.Relative)).Text("bad"));
    }

    [Fact]
    public void AdjacentInlineCode_MoodleAddsExpectedPadding()
    {
        var adjacentCode = Create($"{Code("a")}{Code("b")}");
        Assert.Equal(
            expected: "<code> a </code><code> b</code>",
            actual: adjacentCode.ToMoodleHtmlString());
    }

    [Fact]
    public void CustomNode_CanExtendHtmlAndMoodleVisitationMaps()
    {
        var doc = Create($"Value: {new BadgeNode("v1")} {Code("x")}");

        var htmlMap = HtmlConverter.CreateVisitationMapBuilder()
            .Override<BadgeNode>(static next => (node, visitor) =>
            {
                visitor.GetOutput().Append($"<span class=\"badge\">{node.Label}</span>");
                next(node, visitor);
            })
            .Build();

        var moodleMap = MoodleHtmlConverter.CreateVisitationMapBuilder()
            .Override<BadgeNode>(static next => (node, visitor) =>
            {
                visitor.GetOutput().Append($"<span class=\"badge\">{node.Label}</span>");
                next(node, visitor);
            })
            .Build();

        Assert.Equal(
            expected: "Value: <span class=\"badge\">v1</span> <code>x</code>",
            actual: doc.ToHtmlString(htmlMap));
        Assert.Equal(
            expected: "Value: <span class=\"badge\">v1</span> <code>x</code>",
            actual: doc.ToMoodleHtmlString(moodleMap));

        var ex = Assert.Throws<UnhandledRichTextNodeException>(() => doc.ToHtmlString());
        Assert.Equal(expected: typeof(BadgeNode), actual: ex.NodeType);
    }

    [Fact]
    public void DefaultRichTextItems_ConvertsAsEmpty()
    {
        var defaultRichText = new RichText
        {
            Items = default,
        };

        Assert.Equal(expected: "", actual: defaultRichText.ToHtmlString());
        Assert.Equal(expected: "", actual: defaultRichText.ToMoodleHtmlString());
    }

    [Fact]
    public void MoodleInlineCodeSpacing_PreservesPriorStyledTextOverride()
    {
        var doc = Create($"word{Code("a b")}after");
        var map = HtmlConverter.CreateVisitationMapBuilder()
            .Override<StyledText>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                sb.Append("<span class=\"wrap\">");
                next(node, visitor);
                sb.Append("</span>");
            })
            .AddMoodleInlineCodeSpacing()
            .Build();

        Assert.Equal(
            expected: "word<span class=\"wrap\"><code> a&#160;b </code></span>after",
            actual: doc.ToMoodleHtmlString(map));
    }

    private sealed record BadgeNode(string Label) : IRichTextNode;
}
