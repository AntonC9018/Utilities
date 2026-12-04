using Anton.Utilities.RichText.Docx;
using Anton.Utilities.RichText.Html;
using Anton.Utilities.RichText.Markdown;
using static Anton.Utilities.RichText.RichTextFactory;

namespace Anton.Utilities.RichText.Tests;

public sealed class ReentrancyTests
{
    [Fact]
    public void InterleavedVisitationMapAndConverterCalls_ProduceIndependentOutputs()
    {
        var outerDoc = Create($"Outer {Bold("one")} {Italic("two")}");
        var innerDoc = Create($"Inner {Code("a_b")} {Bold("three")}");

        var map = RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(next => (node, visitor) =>
            {
                visitor.GetOutput().Append(node.Text);
                next(node, visitor);
            })
            .Override<StyledText>(next => (node, visitor) =>
            {
                if (node.Text == "one")
                {
                    var innerVisitor = visitor.Data.Get(InnerMapKey)
                        .CreateVisitor();
                    innerVisitor.AddOutput();
                    innerVisitor.Visit(innerDoc);
                    var innerCustom = innerVisitor.GetOutput()
                        .ToString();
                    var results = visitor.Data.Get(InnerResultsKey);
                    results.Add(innerCustom);

                    var innerHtml = innerDoc.ToHtmlString();
                    var innerMd = innerDoc.ToMarkdownString();
                    var innerDocx = innerDoc.ToDocxRunsXml();
                    results.Add(innerHtml);
                    results.Add(innerMd);
                    results.Add(innerDocx);
                }

                var output = visitor.GetOutput();
                output.Append('[');
                output.Append(node.Text);
                output.Append(']');
                next(node, visitor);
            })
            .Default<RichText>()
            .Build();

        var outerVisitor = map.CreateVisitor();
        outerVisitor.AddOutput();
        outerVisitor.Data.Add(InnerMapKey, map);
        var innerResults = new List<string>();
        outerVisitor.Data.Add(InnerResultsKey, innerResults);

        outerVisitor.Visit(outerDoc);

        var outerOutput = outerVisitor.GetOutput()
            .ToString();
        Assert.Equal(expected: "Outer [one] [two]", actual: outerOutput);
        Assert.Equal(expected: 4, actual: innerResults.Count);
        Assert.Equal(expected: "Inner [a_b] [three]", actual: innerResults[0]);
        Assert.Equal(expected: "Inner <code>a_b</code> <b>three</b>", actual: innerResults[1]);
        Assert.Equal(expected: "Inner `a_b` **three**", actual: innerResults[2]);
        Assert.Contains(expectedSubstring: "<w:rStyle w:val=\"InlineCodeChar\" />", actualString: innerResults[3]);
    }

    [Fact]
    public async Task ConcurrentConversionsAcrossAllConverters_ProduceExactOutputs()
    {
        var rustBlock = MultilineCode(code: "fn a() {}", language: "rust");
        var docA = Create($"Alpha {Bold("bold_a")} {Code("x_y < 1")} {rustBlock}");
        var link = Href("https://example.com")
            .Text("link");
        var docB = Create($"Beta {Italic("italic_b")} {link} {Bold("end")}");

        var map = RichTextVisitorDefaults.CreateBuilder()
            .AddSiblingTracking()
            .Override<PlainText>(next => (node, visitor) =>
            {
                visitor.GetOutput().Append(node.Text);
                next(node, visitor);
            })
            .Override<StyledText>(next => (node, visitor) =>
            {
                var output = visitor.GetOutput();
                output.Append('<');
                output.Append(node.Text);
                if (visitor.Data.GetSibling() is not null)
                {
                    output.Append('|');
                }

                output.Append('>');
                next(node, visitor);
            })
            .Default<Href>()
            .Default<MultilineCodeBlock>()
            .Default<RichText>()
            .Build();

        const int workers = 16;
        const int iterationsPerWorker = 50;

        Task RunWorkerAsync(int workerId)
        {
            return Task.Run(() =>
            {
                for (int i = 0; i < iterationsPerWorker; i++)
                {
                    bool useA = ((workerId + i) % 2) == 0;
                    var doc = useA ? docA : docB;

                    var html = doc.ToHtmlString();
                    var moodle = doc.ToHtmlString(new HtmlConverterOptions
                    {
                        MoodleInlineCodeSpacing = true,
                    });
                    var md = doc.ToMarkdownString();
                    var docx = doc.ToDocxRunsXml();

                    var visitor = map.CreateVisitor();
                    visitor.AddOutput();
                    visitor.Data.AddSiblingTracking();
                    visitor.Visit(doc);
                    var custom = visitor.GetOutput()
                        .ToString();

                    if (useA)
                    {
                        Assert.Equal(
                            expected: "Alpha <b>bold_a</b> <code>x_y &lt; 1</code> <pre><code class=\"language-rust\">fn a() {}</code></pre>",
                            actual: html);
                        Assert.Equal(
                            expected: "Alpha&#160;<b> bold_a </b>&#160;<code> x_y&#160;&lt;&#160;1 </code>&#160;<pre>\nfn&#160;a()&#160;{}\n</pre>\n",
                            actual: moodle);
                        Assert.Equal(
                            expected: "Alpha **bold\\_a** `x_y < 1` ```rust\nfn a() {}\n```\n",
                            actual: md);
                        Assert.Contains(expectedSubstring: "<w:rStyle w:val=\"CodeBlock\" />", actualString: docx);
                        Assert.Equal(expected: "Alpha <bold_a|> <x_y < 1|> ", actual: custom);
                    }
                    else
                    {
                        Assert.Equal(
                            expected: "Beta <i>italic_b</i> <a href=\"https://example.com/\">link</a> <b>end</b>",
                            actual: html);
                        Assert.Equal(
                            expected: "Beta&#160;<i> italic_b </i>&#160;<a href=\"https://example.com/\">link</a>&#160;<b> end</b>",
                            actual: moodle);
                        Assert.Equal(
                            expected: "Beta *italic\\_b* [link](https://example.com/) **end**",
                            actual: md);
                        Assert.Contains(expectedSubstring: "<w:i />", actualString: docx);
                        Assert.Equal(expected: "Beta <italic_b|> link <end>", actual: custom);
                    }
                }
            });
        }

        var tasks = new Task[workers];
        for (int workerId = 0; workerId < workers; workerId++)
        {
            tasks[workerId] = RunWorkerAsync(workerId);
        }

        await Task.WhenAll(tasks);
    }

    private static readonly Key<RichTextVisitationMap> InnerMapKey = new(new("InnerMap"));
    private static readonly Key<List<string>> InnerResultsKey = new(new("InnerResults"));
}
