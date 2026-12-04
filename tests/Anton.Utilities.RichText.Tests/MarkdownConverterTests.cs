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
            expected: "[read `api_v1`](https://example.com/a(b))",
            actual: link.ToMarkdownString());
    }
}
