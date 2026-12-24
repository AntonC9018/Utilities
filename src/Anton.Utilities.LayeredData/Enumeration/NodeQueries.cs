using Anton.Utilities.LayeredData.TreeEnumeration.Infrastructure;

namespace Anton.Utilities.LayeredData.TreeEnumeration;

public static class LayerQueries
{
    extension(IEnumerable<DfsEnumerationContext> builder)
    {
        public IEnumerable<DfsEnumerationContext> Process()
        {
            return builder.SelectWithState(DfsVisitationState.Process);
        }
    }

    extension(MutableNode node)
    {
        public DfsEnumerable Dfs(Action<DfsEnumerable>? contextBuilder = null)
        {
            var ret = new DfsEnumerable(node);
            contextBuilder?.Invoke(ret);
            return ret;
        }

        public IEnumerable<MutableNode> GetDescendantsOrSelf()
        {
            return node
                .Dfs()
                .Process()
                .Select(x => x.Node);
        }

        public IEnumerable<MutableNode> GetLeafLayers()
        {
            return node
                .GetDescendantsOrSelf()
                .Where(x => x.IsLeaf());
        }

        public bool IsLeaf()
        {
            return node.ChildNodes.Count == 0;
        }

        public T? GetValue<T>(NodeDataKey<T> key) where T : class, INodeData<T>
        {
            var t = node.Get(key);
            if (!t.Exists)
            {
                return null;
            }
            if (!(t.Value.GetValue() is { } val))
            {
                return null;
            }

            return val;
        }
    }

    /// <summary>
    /// Applies what every layer of the path does to the config, from the root down. Returns null
    /// when no layer has the config, or the last one that touches it removes it.
    /// </summary>
    public static T? ConstructValue<T>(
        this NodePath path,
        NodeDataKey<T> key,
        IServiceProvider serviceProvider)
        where T : class, INodeData<T>
    {
        var basicOperations = LayeredServices.Operations<T>(
            services: serviceProvider,
            registrationMethod: T.RegistrationMethod);
        T? current = null;

        foreach (var node in path.Path)
        {
            var maybe = node.Get(key);
            if (!maybe.Exists)
            {
                continue;
            }

            var config = maybe.Value;
            if (config.UpdateActions.IsEmpty)
            {
                continue;
            }

            current ??= basicOperations.Empty();
            if (current is null)
            {
                throw new NullBasicOperationsValueException(typeof(T));
            }

            foreach (var a in config.UpdateActions)
            {
                current = a.Update(serviceProvider, current);
                if (current == null)
                {
                    break;
                }
            }
        }
        return current;
    }
}
