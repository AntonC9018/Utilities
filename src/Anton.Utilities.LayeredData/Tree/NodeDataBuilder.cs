namespace Anton.Utilities.LayeredData;

public readonly struct NodeDataBuilder<T>
    where T : class, INodeData<T>
{
    private readonly NodeBuilder _node;
    public NodeDataKey<T> DataKey { get; }
    public MutableNode Node => _node.Node;
    public IServiceProvider SingletonServiceProvider => _node.SingletonServiceProvider;
    public bool IsNull => _node.IsNull;

    public NodeDataBuilder(
        NodeBuilder node,
        NodeDataKey<T> dataKey)
    {
        _node = node;
        DataKey = dataKey;
    }
}

public static class NodeDataBuilderExtensions
{
    extension(NodeBuilder builder)
    {
        public NodeDataBuilder<T> Builder<T>()
            where T : class, INodeData<T>
        {
            return builder.Builder(T.Key);
        }

        public NodeDataBuilder<T> Builder<T>(NodeDataKey<T> key)
            where T : class, INodeData<T>
        {
            return new(node: builder, dataKey: key);
        }

        public void ClearData()
        {
            builder.Node._configs.Clear();
        }
    }

    extension<T>(NodeDataBuilder<T> builder)
        where T : class, INodeData<T>
    {
        private IBasicOperations<T> Operations
        {
            get
            {
                return LayeredServices.Operations<T>(
                    services: builder.SingletonServiceProvider,
                    registrationMethod: T.RegistrationMethod);
            }
        }

        public T ConfigureValue(Action<T> configure)
        {
            var val = builder.Value();
            configure(val);
            return val;
        }

        public T CopyValue(T value)
        {
            var x = builder.Enable();
            value = builder.Operations.Copy(value);
            x.SetValue(value);
            return value;
        }

        public T Value()
        {
            var x = builder.Enable();
            if (x.GetValue() is not { } val)
            {
                val = builder.Operations.Empty();
                if (val is null)
                {
                    throw new NullBasicOperationsValueException(typeof(T));
                }
                x.SetValue(val);
            }
            return val;
        }

        public T? TryGetValue()
        {
            var container = builder.Node.Get(builder.DataKey);
            if (!container.Exists)
            {
                return null;
            }
            if (!(container.Value.GetValue() is { } val))
            {
                return null;
            }

            return val;
        }

        public NodeDataContainer<T> Enable()
        {
            var ret = builder.Node.GetOrAdd(builder.DataKey);
            return ret;
        }

        public void Configure(Action<NodeDataBuilder<T>> configure)
        {
            configure(builder);
        }
    }
}
