namespace Anton.Utilities.Trees;

public static class NodeExtensions
{
    extension<TNode>(TNode node) where TNode : class, INode<TNode>
    {
        /// <param name="addContexts">Adds what the enumeration has to follow, like the path.</param>
        public DfsEnumerable<TNode> Dfs(Action<DfsEnumerable<TNode>>? addContexts = null)
        {
            var ret = new DfsEnumerable<TNode>(node);
            addContexts?.Invoke(ret);
            return ret;
        }

        public IEnumerable<TNode> GetDescendantsOrSelf()
        {
            return node
                .Dfs()
                .Process()
                .Select(x => x.Node);
        }

        public IEnumerable<TNode> GetLeafNodes()
        {
            return node
                .GetDescendantsOrSelf()
                .Where(x => x.IsLeaf());
        }

        public bool IsLeaf() => node.ChildNodes.Count == 0;
    }

    extension<TNode>(IEnumerable<DfsEnumerationContext<TNode>> steps) where TNode : class, INode<TNode>
    {
        /// <summary>Every node once, before the nodes below it.</summary>
        public IEnumerable<DfsEnumerationContext<TNode>> Process() => steps.WithState(DfsVisitationState.Process);

        public IEnumerable<DfsEnumerationContext<TNode>> WithState(DfsVisitationState state)
        {
            foreach (var step in steps)
            {
                if (step.State == state)
                {
                    yield return step;
                }
            }
        }

        /// <summary>Leaves out all steps until this many nodes have been processed.</summary>
        public IEnumerable<DfsEnumerationContext<TNode>> SkipNodes(int count)
        {
            foreach (var step in steps)
            {
                if (count == 0)
                {
                    yield return step;
                }
                else if (step.State == DfsVisitationState.Process)
                {
                    count--;
                }
            }
        }
    }
}
