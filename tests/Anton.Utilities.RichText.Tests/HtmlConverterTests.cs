using Anton.Utilities.RichText.Html;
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

        var moodleHtml = str.ToHtmlString(new HtmlConverterOptions
        {
            MoodleInlineCodeSpacing = true,
        });
        Assert.Equal(
            expected: "Pick&#160;<code> foo&#160;&lt;bar&gt; </code>&#160;or&#160;<b> baz</b>,&#160;then&#160;<i> qux</i>!",
            actual: moodleHtml);
    }

    [Fact]
    public void AdjacentStyledText_DoesNotCrashInDefaultOrMoodleMode()
    {
        var adjacent = Create($"{Bold("first")}{Italic("second")}{Code("third")}");
        Assert.Equal(
            expected: "<b>first</b><i>second</i><code>third</code>",
            actual: adjacent.ToHtmlString());

        var adjacentMoodle = adjacent.ToHtmlString(new HtmlConverterOptions
        {
            MoodleInlineCodeSpacing = true,
        });
        Assert.Equal(
            expected: "<b> first </b><i> second </i><code> third</code>",
            actual: adjacentMoodle);

        var withSeparatorAndEmpty = Create($"{Bold("first")}{Italic(", second")}{Code("")}{Text(".")}");
        Assert.Equal(
            expected: "<b>first</b><i>, second</i><code></code>.",
            actual: withSeparatorAndEmpty.ToHtmlString());

        var withSeparatorMoodle = withSeparatorAndEmpty.ToHtmlString(new HtmlConverterOptions
        {
            MoodleInlineCodeSpacing = true,
        });
        Assert.Equal(
            expected: "<b> first</b><i> ,&#160;second</i><code> </code>.",
            actual: withSeparatorMoodle);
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
}
