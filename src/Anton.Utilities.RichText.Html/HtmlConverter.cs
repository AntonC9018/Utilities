using System.Buffers;
using System.Collections.Immutable;
using System.Net;
using System.Text;

namespace Anton.Utilities.RichText.Html;

public readonly record struct HtmlConverterOptions()
{
    public bool MoodleInlineCodeSpacing { get; init; } = false;
}

public static class HtmlConverter
{
    private readonly record struct StyleTag(StyleFlags Mask, string Tag);

    private static readonly StyleTag[] StyleTags =
    [
        new(StyleFlags.Bold | StyleFlags.Caps, "b"),
        new(StyleFlags.Italic, "i"),
        new(StyleFlags.Code | StyleFlags.Formula, "code"),
    ];

    private static readonly SearchValues<char> Separators = SearchValues.Create(".,;:\n\r!");

    public static string ToHtmlString(this IRichTextNode richText)
    {
        return ToHtmlString(richText, options: default);
    }

    public static string ToHtmlString(
        this IRichTextNode richText,
        HtmlConverterOptions options)
    {
        ArgumentNullException.ThrowIfNull(richText);
        var sb = new StringBuilder();
        ToHtml(richText, sb, options);
        return sb.ToString();
    }

    public static void ToHtml(
        this IRichTextNode richText,
        StringBuilder output,
        HtmlConverterOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(output);

        var visitor = new HtmlVisitor(output, options);
        richText.Accept(ref visitor);
    }

    private struct HtmlVisitor(
        StringBuilder output,
        HtmlConverterOptions options) : IRichTextVisitor
    {
        private readonly StringBuilder _sb = output;
        private readonly bool _moodleInlineCodeSpacing = options.MoodleInlineCodeSpacing;
        private IRichTextNode? _nextSibling;

        public void VisitPlainText(PlainText node)
        {
            AppendEncodedText(node.Text);
        }

        public void VisitStyledText(StyledText node)
        {
            var style = node.Style;
            foreach (var tag in StyleTags)
            {
                if ((style & tag.Mask) != 0)
                {
                    _sb.Append('<');
                    _sb.Append(tag.Tag);
                    _sb.Append('>');
                }
            }

            if (_moodleInlineCodeSpacing && style != StyleFlags.None)
            {
                _sb.Append(' ');
            }

            AppendEncodedText(node.Text);

            if (_moodleInlineCodeSpacing
                && style != StyleFlags.None
                && _nextSibling is { } sibling)
            {
                if (CheckStartsWithSeparator(sibling) == SeparatorCheckResult.NonSeparator)
                {
                    _sb.Append(' ');
                }
            }

            for (int i = StyleTags.Length - 1; i >= 0; i--)
            {
                var tag = StyleTags[i];
                if ((style & tag.Mask) != 0)
                {
                    _sb.Append("</");
                    _sb.Append(tag.Tag);
                    _sb.Append('>');
                }
            }
        }

        public void VisitHref(Href node)
        {
            var urlText = node.Url.ToString();
            var encodedUrl = WebUtility.HtmlEncode(urlText);
            _sb.Append("<a href=\"");
            _sb.Append(encodedUrl);
            _sb.Append("\">");

            var savedSibling = _nextSibling;
            _nextSibling = null;
            node.Text.Accept(ref this);
            _nextSibling = savedSibling;

            _sb.Append("</a>");
        }

        public void VisitRichText(RichText node)
        {
            var items = node.Items;
            if (items.IsDefaultOrEmpty)
            {
                return;
            }

            if (!_moodleInlineCodeSpacing)
            {
                foreach (var item in items)
                {
                    item.Accept(ref this);
                }

                return;
            }

            var savedSibling = _nextSibling;
            for (int i = 0; i < items.Length; i++)
            {
                _nextSibling = FindNextNonEmptySibling(
                    items: items,
                    startIndex: i + 1,
                    fallback: savedSibling);
                items[i].Accept(ref this);
            }

            _nextSibling = savedSibling;
        }

        public void VisitMultilineCodeBlock(MultilineCodeBlock node)
        {
            if (_moodleInlineCodeSpacing)
            {
                _sb.Append("<pre>\n");
                AppendEncodedText(node.Code);
                _sb.Append("\n</pre>\n");
                return;
            }

            _sb.Append("<pre><code");
            if (!string.IsNullOrWhiteSpace(node.Language))
            {
                var trimmedLanguage = node.Language.Trim();
                var encodedLanguage = WebUtility.HtmlEncode(trimmedLanguage);
                _sb.Append(" class=\"language-");
                _sb.Append(encodedLanguage);
                _sb.Append('"');
            }

            _sb.Append('>');
            _sb.Append(WebUtility.HtmlEncode(node.Code));
            _sb.Append("</code></pre>");
        }

        private void AppendEncodedText(string text)
        {
            if (!_moodleInlineCodeSpacing)
            {
                _sb.Append(WebUtility.HtmlEncode(text));
                return;
            }

            const char nonBreakingSpace = '\u00A0';
            var withNbsp = text.Contains(' ')
                ? text.Replace(' ', nonBreakingSpace)
                : text;
            _sb.Append(WebUtility.HtmlEncode(withNbsp));
        }
    }

    private enum SeparatorCheckResult
    {
        Empty,
        Separator,
        NonSeparator,
    }

    private static IRichTextNode? FindNextNonEmptySibling(
        ImmutableArray<IRichTextNode> items,
        int startIndex,
        IRichTextNode? fallback)
    {
        for (int i = startIndex; i < items.Length; i++)
        {
            if (CheckStartsWithSeparator(items[i]) != SeparatorCheckResult.Empty)
            {
                return items[i];
            }
        }

        return fallback;
    }

    private static SeparatorCheckResult CheckStartsWithSeparator(string text)
    {
        if (text.Length == 0)
        {
            return SeparatorCheckResult.Empty;
        }

        if (Separators.Contains(text[0]))
        {
            return SeparatorCheckResult.Separator;
        }

        return SeparatorCheckResult.NonSeparator;
    }

    private static SeparatorCheckResult CheckStartsWithSeparator(IRichTextNode node)
    {
        string? text = node switch
        {
            PlainText plainText => plainText.Text,
            StyledText styledText => styledText.Text,
            _ => null,
        };
        if (text is not null)
        {
            return CheckStartsWithSeparator(text);
        }

        switch (node)
        {
            case Href:
                return SeparatorCheckResult.NonSeparator;
            case MultilineCodeBlock:
                return SeparatorCheckResult.Separator;
            case RichText richText:
                if (richText.Items.IsDefaultOrEmpty)
                {
                    return SeparatorCheckResult.Empty;
                }

                foreach (var item in richText.Items)
                {
                    var result = CheckStartsWithSeparator(item);
                    if (result != SeparatorCheckResult.Empty)
                    {
                        return result;
                    }
                }

                return SeparatorCheckResult.Empty;
            default:
                throw new UnhandledRichTextNodeException(node.GetType());
        }
    }
}
