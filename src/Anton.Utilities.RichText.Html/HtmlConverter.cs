using System.Net;
using System.Text;

namespace Anton.Utilities.RichText.Html;

public static class HtmlConverter
{
    private readonly record struct StyleTag(StyleFlags Mask, string Tag);

    private static readonly StyleTag[] StyleTags =
    [
        new(StyleFlags.Bold | StyleFlags.Caps, "b"),
        new(StyleFlags.Italic, "i"),
        new(StyleFlags.Code | StyleFlags.Formula, "code"),
    ];

    private static readonly RichTextVisitationMap DefaultVisitationMap =
        CreateVisitationMapBuilder().Build();

    public static RichTextVisitationMapBuilder CreateVisitationMapBuilder()
    {
        return RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(static next => (node, visitor) =>
            {
                visitor.GetOutput().Append(WebUtility.HtmlEncode(node.Text));
                next(node, visitor);
            })
            .Override<StyledText>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                AppendOpeningStyleTags(sb, node.Style);
                sb.Append(WebUtility.HtmlEncode(node.Text));
                AppendClosingStyleTags(sb, node.Style);
                next(node, visitor);
            })
            .Override<Href>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                var encodedUrl = WebUtility.HtmlEncode(node.Url.ToString());
                sb.Append("<a href=\"");
                sb.Append(encodedUrl);
                sb.Append("\">");
                next(node, visitor);
                sb.Append("</a>");
            })
            .Override<MultilineCodeBlock>(static next => (node, visitor) =>
            {
                AppendMultilineCodeBlock(visitor.GetOutput(), node);
                next(node, visitor);
            })
            .Default<RichText>();
    }

    public static string ToHtmlString(
        this IRichTextNode richText,
        RichTextVisitationMap? visitationMap = null)
    {
        ArgumentNullException.ThrowIfNull(richText);
        var sb = new StringBuilder();
        ToHtml(richText, sb, visitationMap);
        return sb.ToString();
    }

    public static void ToHtml(
        this IRichTextNode richText,
        StringBuilder output,
        RichTextVisitationMap? visitationMap = null)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(output);

        var visitor = (visitationMap ?? DefaultVisitationMap).CreateVisitor();
        visitor.AddOutput(output);
        visitor.Visit(richText);
    }

    public static void AppendOpeningStyleTags(StringBuilder output, StyleFlags style)
    {
        ArgumentNullException.ThrowIfNull(output);
        foreach (var tag in StyleTags)
        {
            if ((style & tag.Mask) != 0)
            {
                output.Append('<');
                output.Append(tag.Tag);
                output.Append('>');
            }
        }
    }

    public static void AppendClosingStyleTags(StringBuilder output, StyleFlags style)
    {
        ArgumentNullException.ThrowIfNull(output);
        for (int i = StyleTags.Length - 1; i >= 0; i--)
        {
            var tag = StyleTags[i];
            if ((style & tag.Mask) != 0)
            {
                output.Append("</");
                output.Append(tag.Tag);
                output.Append('>');
            }
        }
    }

    private static void AppendMultilineCodeBlock(StringBuilder sb, MultilineCodeBlock node)
    {
        sb.Append("<pre><code");
        if (!string.IsNullOrWhiteSpace(node.Language))
        {
            var trimmedLanguage = node.Language.Trim();
            var encodedLanguage = WebUtility.HtmlEncode(trimmedLanguage);
            sb.Append(" class=\"language-");
            sb.Append(encodedLanguage);
            sb.Append('"');
        }

        sb.Append('>');
        sb.Append(WebUtility.HtmlEncode(node.Code));
        sb.Append("</code></pre>");
    }
}
