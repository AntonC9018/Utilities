using System.Buffers;
using System.Text;

namespace Anton.Utilities.RichText.Markdown;

public static class MarkdownConverter
{
    private static readonly SearchValues<char> EscapedChars = SearchValues.Create(@"\`*_{}[]()#+-.!|>");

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
                AppendEscapedString(_sb, node.Text);
            }

            if (isItalic)
            {
                _sb.Append('*');
            }

            if (isBoldOrCaps)
            {
                _sb.Append("**");
            }
        }

        public void VisitHref(Href node)
        {
            _sb.Append('[');
            node.Text.Accept(ref this);
            var urlText = node.Url.ToString();
            _sb.Append("](");
            _sb.Append(urlText);
            _sb.Append(')');
        }

        public void VisitRichText(RichText node)
        {
            var items = node.Items;
            if (items.IsDefaultOrEmpty)
            {
                return;
            }

            foreach (var item in items)
            {
                item.Accept(ref this);
            }
        }

        public void VisitMultilineCodeBlock(MultilineCodeBlock node)
        {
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

    private static void AppendInlineCode(StringBuilder sb, string code)
    {
        int maxRun = GetMaxConsecutiveBackticks(code);
        if (maxRun == 0)
        {
            sb.Append('`');
            sb.Append(code);
            sb.Append('`');
            return;
        }

        int fenceLength = maxRun + 1;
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
