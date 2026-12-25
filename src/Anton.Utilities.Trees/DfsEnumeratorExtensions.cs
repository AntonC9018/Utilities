namespace Anton.Utilities.Trees;

public static class DfsEnumeratorExtensions
{
    /// <summary>
    /// Moves past everything below the current node. Returns false when the enumeration ended.
    /// </summary>
    public static bool SkipCurrentChildren<TNode>(this DfsEnumerator<TNode> enumerator)
        where TNode : class, INode<TNode>
    {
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
