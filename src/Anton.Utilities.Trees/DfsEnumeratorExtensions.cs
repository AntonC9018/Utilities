namespace Anton.Utilities.Trees;

public static class DfsEnumeratorExtensions
{
    /// <summary>
    /// Moves past everything below the current node, to its
    /// <see cref="DfsVisitationState.AfterProcess"/>. Returns false when the enumeration ended.
    /// </summary>
    public static bool SkipCurrentChildren<TNode>(this DfsEnumerator<TNode> enumerator)
        where TNode : class, INode<TNode>
    {
        // Before that the action would leave out the node itself.
        while (enumerator.Current.State == DfsVisitationState.BeforeProcess)
        {
            if (!enumerator.MoveNext())
            {
                return false;
            }
        }

        if (enumerator.Current.State == DfsVisitationState.AfterProcess)
        {
            return true;
        }

        enumerator.Action = DfsAction.KeepPreventingRecursion;
        while (enumerator.MoveNext())
        {
            if (enumerator.Current.State == DfsVisitationState.AfterProcess)
            {
                enumerator.Action = DfsAction.Recurse;
                return true;
            }
        }
        return false;
    }
}
