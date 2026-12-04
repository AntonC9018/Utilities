using System.Diagnostics;

namespace Anton.Utilities.RichText;

public static class SiblingTracking
{
    public static void AddSiblingTracking(this VisitationContextData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.Add(Key, new());
    }

    public static IRichTextNode? GetSibling(this VisitationContextData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Get(Key).Current;
    }

    public static RichTextVisitationMapBuilder AddSiblingTracking(
        this RichTextVisitationMapBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Each(static next => (node, visitor) =>
        {
            var siblingContext = visitor.Data.Get(Key);
            var previousSibling = siblingContext.Current;
            var mySibling = siblingContext.AdvanceCurrentFrame();

            var children = visitor.GetChildren(node);
            bool pushed = false;
            try
            {
                if (children.MoveNext())
                {
                    siblingContext.Push(children);
                    pushed = true;
                }
            }
            finally
            {
                if (!pushed)
                {
                    children.Dispose();
                }
            }

            siblingContext.Current = mySibling;
            try
            {
                next(node, visitor);
            }
            finally
            {
                if (pushed)
                {
                    siblingContext.PopAndDispose();
                }

                siblingContext.Current = previousSibling;
            }
        });
    }

    private sealed class Context
    {
        private readonly List<IEnumerator<IRichTextNode>> _frames = new();

        public IRichTextNode? Current { get; set; }

        public IRichTextNode? AdvanceCurrentFrame()
        {
            if (_frames.Count == 0)
            {
                return null;
            }

            var top = _frames[^1];
            if (!top.MoveNext())
            {
                return null;
            }

            return top.Current;
        }

        public void Push(IEnumerator<IRichTextNode> children)
        {
            _frames.Add(children);
        }

        public void PopAndDispose()
        {
            Debug.Assert(_frames.Count > 0, "Sibling tracking stack must not be empty when popping.");
            int lastIndex = _frames.Count - 1;
            var frame = _frames[lastIndex];
            _frames.RemoveAt(lastIndex);
            frame.Dispose();
        }
    }

    private static readonly Key<Context> Key = new(new(nameof(SiblingTracking)));
}
