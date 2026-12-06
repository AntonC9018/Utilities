using System.Buffers;
using System.Collections.Immutable;
using System.Text;

namespace Anton.Utilities.RichText.Markdown;

public static class MarkdownConverter
{
    private static readonly SearchValues<char> EscapedChars = SearchValues.Create(@"\`*_{}[]()#+-.!|<>&");

    private static readonly RichTextVisitationMap DefaultVisitationMap =
        CreateVisitationMapBuilder().Build();

    public static RichTextVisitationMapBuilder CreateVisitationMapBuilder()
    {
        return RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(static next => (node, visitor) =>
            {
                AppendEscapedString(visitor.GetOutput(), node.Text);
                next(node, visitor);
            })
            .Override<StyledText>(static next => (node, visitor) =>
            {
                AppendStyledText(visitor.GetOutput(), node);
                next(node, visitor);
            })
            .Override<Href>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                sb.Append('[');
                next(node, visitor);
                sb.Append("](<");
                sb.Append(node.Url.AbsoluteUri);
                sb.Append(">)");
            })
            .Override<RichText>(static _ => (node, visitor) =>
            {
                var items = node.Items;
                if (items.IsDefaultOrEmpty)
                {
                    return;
                }

                for (int i = 0; i < items.Length; i++)
                {
                    if (visitor.Data.Action != VisitationAction.Recurse)
                    {
                        return;
                    }

                    var item = items[i];
                    if (TryMergeAdjacentInlineCode(items, ref i, out var merged))
                    {
                        visitor.Visit(merged);
                        continue;
                    }

                    visitor.Visit(item);
                }
            })
            .Override<MultilineCodeBlock>(static next => (node, visitor) =>
            {
                AppendMultilineCodeBlock(visitor.GetOutput(), node);
                next(node, visitor);
            });
    }

    public static string ToMarkdownString(
        this IRichTextNode richText,
        RichTextVisitationMap? visitationMap = null)
    {
        ArgumentNullException.ThrowIfNull(richText);
        var sb = new StringBuilder();
        ToMarkdown(richText, sb, visitationMap);
        return sb.ToString();
    }

    public static void ToMarkdown(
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

    private static bool TryMergeAdjacentInlineCode(
        ImmutableArray<IRichTextNode> items,
        ref int index,
        out StyledText merged)
    {
        if (items[index] is not StyledText first)
        {
            merged = null!;
            return false;
        }

        if (!IsInlineCode(first.Style))
        {
            merged = null!;
            return false;
        }

        if (index + 1 >= items.Length)
        {
            merged = null!;
            return false;
        }

        if (items[index + 1] is not StyledText second)
        {
            merged = null!;
            return false;
        }

        if (second.Style != first.Style)
        {
            merged = null!;
            return false;
        }

        var combined = new StringBuilder(first.Text);
        combined.Append(second.Text);
        index++;

        while (index + 1 < items.Length)
        {
            if (items[index + 1] is not StyledText following)
            {
                break;
            }

            if (following.Style != first.Style)
            {
                break;
            }

            combined.Append(following.Text);
            index++;
        }

        merged = new StyledText
        {
            Text = combined.ToString(),
            Style = first.Style,
        };
        return true;
    }

    private static bool IsInlineCode(StyleFlags style)
    {
        return (style & (StyleFlags.Code | StyleFlags.Formula)) != 0;
    }

    private static void AppendStyledText(StringBuilder sb, StyledText node)
    {
        var style = node.Style;
        bool isBoldOrCaps = (style & (StyleFlags.Bold | StyleFlags.Caps)) != 0;
        bool isItalic = (style & StyleFlags.Italic) != 0;
        bool isCode = IsInlineCode(style);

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
            sb.Append(node.Text.AsSpan(start: 0, length: leading));
        }

        if (isBoldOrCaps)
        {
            sb.Append("**");
        }

        if (isItalic)
        {
            sb.Append('*');
        }

        if (isCode)
        {
            AppendInlineCode(sb, node.Text);
        }
        else
        {
            var content = node.Text.AsSpan(
                start: leading,
                length: node.Text.Length - leading - trailing);
            AppendEscapedString(sb, content);
        }

        if (isItalic)
        {
            sb.Append('*');
        }

        if (isBoldOrCaps)
        {
            sb.Append("**");
        }

        if (trailing > 0)
        {
            sb.Append(node.Text.AsSpan(node.Text.Length - trailing));
        }
    }

    private static void AppendMultilineCodeBlock(StringBuilder sb, MultilineCodeBlock node)
    {
        if (sb.Length > 0)
        {
            if (sb[^1] is not ('\n' or '\r'))
            {
                sb.Append('\n');
            }
        }

        int maxBacktickRun = GetMaxConsecutiveBackticks(node.Code);
        int fenceLength = Math.Max(3, maxBacktickRun + 1);
        sb.Append('`', fenceLength);
        if (!string.IsNullOrWhiteSpace(node.Language))
        {
            var languageTag = node.Language.Trim();
            sb.Append(languageTag);
        }

        sb.Append('\n');
        sb.Append(node.Code);
        if (node.Code.Length > 0)
        {
            char last = node.Code[^1];
            if (last != '\n' && last != '\r')
            {
                sb.Append('\n');
            }
        }

        sb.Append('`', fenceLength);
        sb.Append('\n');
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
