using System.Buffers;
using System.Net;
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

                HtmlConverter.AppendOpeningStyleTags(sb, node.Style);
                if (state.NeedsLeadingSpace)
                {
                    sb.Append(' ');
                }

                AppendEncodedWithNbsp(sb, node.Text);
                state.RecordPendingTrailingSpace(sb.Length);
                HtmlConverter.AppendClosingStyleTags(sb, node.Style);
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

    private static void AppendEncodedWithNbsp(StringBuilder sb, string text)
    {
        const char nonBreakingSpace = '\u00A0';
        var withNbsp = text.Contains(' ')
            ? text.Replace(' ', nonBreakingSpace)
            : text;
        sb.Append(WebUtility.HtmlEncode(withNbsp));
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
