using System.Buffers;
using System.Text;

namespace Anton.Utilities.RichText.Markdown;

public static class MarkdownConverter
{
    private static readonly SearchValues<char> EscapedChars = SearchValues.Create(@"\`*_{}[]()#+-.!|<>&");

    public static string ToMarkdownString(this IRichTextNode richText)
    {
        ArgumentNullException.ThrowIfNull(richText);
        var sb = new StringBuilder();
        ToMarkdown(richText, sb);
        return sb.ToString();
    }

    public static void ToMarkdown(
        this IRichTextNode richText,
        StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(output);

        var visitor = new MarkdownVisitor(output);
        richText.Accept(ref visitor);
    }

    private struct MarkdownVisitor(StringBuilder output) : IRichTextVisitor
    {
        private readonly StringBuilder _sb = output;

        public void VisitPlainText(PlainText node)
        {
            AppendEscapedString(_sb, node.Text);
        }

        public void VisitStyledText(StyledText node)
        {
            var style = node.Style;
            bool isBoldOrCaps = (style & (StyleFlags.Bold | StyleFlags.Caps)) != 0;
            bool isItalic = (style & StyleFlags.Italic) != 0;
            bool isCode = (style & (StyleFlags.Code | StyleFlags.Formula)) != 0;

            int leading = 0;
            int trailing = 0;
            if (!isCode)
            {
                leading = CountBoundaryWhitespace(text: node.Text, leading: true);
                trailing = CountBoundaryWhitespace(text: node.Text, leading: false);
                if (leading + trailing > node.Text.Length)
                {
                    trailing = node.Text.Length - leading;
                }
            }
            if (leading > 0)
            {
                _sb.Append(node.Text.AsSpan(start: 0, length: leading));
            }

            if (isBoldOrCaps)
            {
                _sb.Append("**");
            }
            if (isItalic)
            {
                _sb.Append('*');
            }

            if (isCode)
            {
                AppendInlineCode(_sb, node.Text);
            }
            else
            {
                var content = node.Text.AsSpan(
                    start: leading,
                    length: node.Text.Length - leading - trailing);
                AppendEscapedString(_sb, content);
            }

            if (isItalic)
            {
                _sb.Append('*');
            }

            if (isBoldOrCaps)
            {
                _sb.Append("**");
            }
            if (trailing > 0)
            {
                _sb.Append(node.Text.AsSpan(node.Text.Length - trailing));
            }
        }

        public void VisitHref(Href node)
        {
            _sb.Append('[');
            node.Text.Accept(ref this);
            var urlText = node.Url.AbsoluteUri;
            _sb.Append("](");
            _sb.Append('<');
            _sb.Append(urlText);
            _sb.Append('>');
            _sb.Append(')');
        }

        public void VisitRichText(RichText node)
        {
            var items = node.Items;
            if (items.IsDefaultOrEmpty)
            {
                return;
            }

            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (item is StyledText first && (first.Style & (StyleFlags.Code | StyleFlags.Formula)) != 0)
                {
                    var combined = new StringBuilder(first.Text);
                    while (i + 1 < items.Length
                        && items[i + 1] is StyledText next
                        && next.Style == first.Style)
                    {
                        combined.Append(next.Text);
                        i++;
                    }
                    VisitStyledText(new StyledText
                    {
                        Text = combined.ToString(),
                        Style = first.Style,
                    });
                    continue;
                }
                item.Accept(ref this);
            }
        }

        public void VisitMultilineCodeBlock(MultilineCodeBlock node)
        {
            if (_sb.Length > 0 && _sb[^1] is not ('\n' or '\r'))
            {
                _sb.Append('\n');
            }
            int maxBacktickRun = GetMaxConsecutiveBackticks(node.Code);
            int fenceLength = Math.Max(3, maxBacktickRun + 1);
            _sb.Append('`', fenceLength);
            if (!string.IsNullOrWhiteSpace(node.Language))
            {
                var languageTag = node.Language.Trim();
                _sb.Append(languageTag);
            }

            _sb.Append('\n');
            _sb.Append(node.Code);
            if (node.Code.Length > 0)
            {
                char last = node.Code[^1];
                if (last != '\n' && last != '\r')
                {
                    _sb.Append('\n');
                }
            }

            _sb.Append('`', fenceLength);
            _sb.Append('\n');
        }
    }

    private static int CountBoundaryWhitespace(string text, bool leading)
    {
        int count = 0;
        if (leading)
        {
            while (count < text.Length && char.IsWhiteSpace(text[count]))
            {
                count++;
            }
        }
        else
        {
            while (count < text.Length && char.IsWhiteSpace(text[^(count + 1)]))
            {
                count++;
            }
        }

        return count;
    }

    private static void AppendInlineCode(StringBuilder sb, string code)
    {
        if (code.Length == 0)
        {
            return;
        }

        int maxRun = GetMaxConsecutiveBackticks(code);
        int fenceLength = Math.Max(1, maxRun + 1);
        bool needsPadding = NeedsInlineCodePadding(code);
        sb.Append('`', fenceLength);
        if (needsPadding)
        {
            sb.Append(' ');
        }

        sb.Append(code);
        if (needsPadding)
        {
            sb.Append(' ');
        }

        sb.Append('`', fenceLength);
    }

    private static bool NeedsInlineCodePadding(string code)
    {
        if (code.Length == 0)
        {
            return false;
        }

        if (code[0] == '`')
        {
            return true;
        }

        if (code[^1] == '`')
        {
            return true;
        }

        if (code[0] != ' ')
        {
            return false;
        }

        if (code[^1] != ' ')
        {
            return false;
        }

        foreach (char ch in code)
        {
            if (ch != ' ')
            {
                return true;
            }
        }

        return false;
    }

    private static int GetMaxConsecutiveBackticks(ReadOnlySpan<char> text)
    {
        int maxRun = 0;
        int currentRun = 0;
        foreach (char ch in text)
        {
            if (ch == '`')
            {
                currentRun++;
                if (currentRun > maxRun)
                {
                    maxRun = currentRun;
                }
            }
            else
            {
                currentRun = 0;
            }
        }

        return maxRun;
    }

    private static void AppendEscapedString(StringBuilder sb, ReadOnlySpan<char> text)
    {
        var current = text;
        while (true)
        {
            int until = current.IndexOfAny(EscapedChars);
            if (until == -1)
            {
                sb.Append(current);
                break;
            }

            var part = current[..until];
            sb.Append(part);
            sb.Append('\\');
            sb.Append(current[until]);

            current = current[(until + 1)..];
        }
    }
}
