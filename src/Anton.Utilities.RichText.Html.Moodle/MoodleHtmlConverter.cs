using System.Buffers;
using System.Text;

namespace Anton.Utilities.RichText.Html.Moodle;

public static class MoodleHtmlConverter
{
    private static readonly SearchValues<char> Separators = SearchValues.Create(".,;:\n\r!? \t");

    private static readonly Key<MoodleSpacingState> StateKey =
        new(new(nameof(MoodleSpacingState)));

    private static readonly RichTextVisitationMap DefaultVisitationMap =
        CreateVisitationMapBuilder().Build();

    public static void AddMoodleInlineCodeSpacing(this VisitationContextData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.Add(StateKey, new MoodleSpacingState());
    }

    public static RichTextVisitationMapBuilder AddMoodleInlineCodeSpacing(
        this RichTextVisitationMapBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .Override<PlainText>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                var state = visitor.Data.Get(StateKey);
                state.OnTextStarting(sb, node.Text);
                next(node, visitor);
                state.OnTextEnded(node.Text);
            })
            .Override<StyledText>(static next => (node, visitor) =>
            {
                var sb = visitor.GetOutput();
                var state = visitor.Data.Get(StateKey);
                state.OnTextStarting(sb, node.Text);

                if ((node.Style & (StyleFlags.Code | StyleFlags.Formula)) == 0)
                {
                    next(node, visitor);
                    state.OnTextEnded(node.Text);
                    return;
                }

                int startIndex = sb.Length;
                var moodleNode = WithMoodleCodeText(node, prependSpace: state.NeedsLeadingSpace);
                next(moodleNode, visitor);
                int closingCodeIndex = FindLastIndexOf(sb, startIndex, "</code>");
                if (closingCodeIndex >= 0)
                {
                    state.RecordPendingTrailingSpace(closingCodeIndex);
                }

                state.OnTextEnded(node.Text);
            })
            .Override<MultilineCodeBlock>(static next => (node, visitor) =>
            {
                visitor.Data.Get(StateKey).OnSeparatorBlock(visitor.GetOutput());
                next(node, visitor);
            });
    }

    public static RichTextVisitationMapBuilder CreateVisitationMapBuilder()
    {
        return HtmlConverter.CreateVisitationMapBuilder()
            .AddMoodleInlineCodeSpacing();
    }

    public static string ToMoodleHtmlString(
        this IRichTextNode richText,
        RichTextVisitationMap? visitationMap = null)
    {
        ArgumentNullException.ThrowIfNull(richText);
        var sb = new StringBuilder();
        ToMoodleHtml(richText, sb, visitationMap);
        return sb.ToString();
    }

    public static void ToMoodleHtml(
        this IRichTextNode richText,
        StringBuilder output,
        RichTextVisitationMap? visitationMap = null)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(output);

        var visitor = (visitationMap ?? DefaultVisitationMap).CreateVisitor();
        visitor.AddOutput(output);
        visitor.Data.AddMoodleInlineCodeSpacing();
        visitor.Visit(richText);
    }

    private static StyledText WithMoodleCodeText(StyledText node, bool prependSpace)
    {
        bool hasSpace = node.Text.Contains(' ');
        if (!prependSpace && !hasSpace)
        {
            return node;
        }

        const char nonBreakingSpace = '\u00A0';
        string replaced = hasSpace
            ? node.Text.Replace(' ', nonBreakingSpace)
            : node.Text;
        string text = prependSpace
            ? $" {replaced}"
            : replaced;
        return new StyledText
        {
            Text = text,
            Style = node.Style,
        };
    }

    private static int FindLastIndexOf(StringBuilder sb, int startIndex, string value)
    {
        int maxStart = sb.Length - value.Length;
        for (int i = maxStart; i >= startIndex; i--)
        {
            if (MatchesAt(sb, i, value))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool MatchesAt(StringBuilder sb, int index, string value)
    {
        for (int j = 0; j < value.Length; j++)
        {
            if (sb[index + j] != value[j])
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSeparator(char ch)
    {
        return char.IsWhiteSpace(ch) || Separators.Contains(ch);
    }

    private enum SeparatorBoundary
    {
        None,
        Separator,
        NonSeparator,
    }

    private sealed class MoodleSpacingState
    {
        private SeparatorBoundary _lastBoundary = SeparatorBoundary.None;
        private List<int>? _pendingTrailingSpaceIndices;

        public bool NeedsLeadingSpace => _lastBoundary != SeparatorBoundary.Separator;

        public void OnTextStarting(StringBuilder sb, string text)
        {
            if (text.Length == 0)
            {
                return;
            }

            var startBoundary = IsSeparator(text[0])
                ? SeparatorBoundary.Separator
                : SeparatorBoundary.NonSeparator;
            ResolvePending(sb, startBoundary);
        }

        public void OnTextEnded(string text)
        {
            if (text.Length == 0)
            {
                return;
            }

            _lastBoundary = IsSeparator(text[^1])
                ? SeparatorBoundary.Separator
                : SeparatorBoundary.NonSeparator;
        }

        public void OnSeparatorBlock(StringBuilder sb)
        {
            ResolvePending(sb, SeparatorBoundary.Separator);
            _lastBoundary = SeparatorBoundary.Separator;
        }

        public void RecordPendingTrailingSpace(int insertIndex)
        {
            _pendingTrailingSpaceIndices ??= new(2);
            _pendingTrailingSpaceIndices.Add(insertIndex);
        }

        private void ResolvePending(StringBuilder sb, SeparatorBoundary nextBoundary)
        {
            if (_pendingTrailingSpaceIndices is not { Count: > 0 } indices)
            {
                return;
            }

            if (nextBoundary == SeparatorBoundary.NonSeparator)
            {
                for (int i = indices.Count - 1; i >= 0; i--)
                {
                    sb.Insert(indices[i], ' ');
                }
            }

            indices.Clear();
        }
    }
}
