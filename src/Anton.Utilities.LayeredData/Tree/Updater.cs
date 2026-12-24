namespace Anton.Utilities.LayeredData;

public interface IUpdaterBase
{
}

public interface IUpdater<T> : IUpdaterBase
    where T : class, INodeData<T>
{
    public T? Update(IServiceProvider scopedServiceProvider, T value);
}

public interface IMergeValueUpdaterBase
{
    object Value { get; set; }
}

public sealed class MergeValueUpdater<T> : IUpdater<T>, IMergeValueUpdaterBase
    where T : class, INodeData<T>
{
    public T Value { get; set; }

    object IMergeValueUpdaterBase.Value
    {
        get => Value;
        set => Value = (T) value;
    }

    public MergeValueUpdater(T initialValue)
    {
        Value = initialValue;
    }

    public T? Update(IServiceProvider scopedServiceProvider, T value)
    {
        var merger = LayeredServices.Merger<T>(
            services: scopedServiceProvider,
            registrationMethod: T.RegistrationMethod);
        var ret = merger.Merge(from: Value, into: value);
        return ret;
    }
}

public sealed class DelegateUpdater<T> : IUpdater<T>
    where T : class, INodeData<T>
{
    private readonly Func<IServiceProvider, T, T?> _action;

    public DelegateUpdater(Func<IServiceProvider, T, T?> action)
    {
        _action = action;
    }

    public T? Update(IServiceProvider scopedServiceProvider, T value) => _action(scopedServiceProvider, value);
}

public sealed class RemoveValueUpdater<T> : IUpdater<T>
    where T : class, INodeData<T>
{
    public static readonly RemoveValueUpdater<T> Instance = new();
    public T? Update(IServiceProvider scopedServiceProvider, T value) => null;
}

public sealed class ResetValueUpdater<T> : IUpdater<T>
    where T : class, INodeData<T>
{
    public static readonly ResetValueUpdater<T> Instance = new();

    public T? Update(IServiceProvider scopedServiceProvider, T value)
    {
        var basicOps = LayeredServices.Operations<T>(
            services: scopedServiceProvider,
            registrationMethod: T.RegistrationMethod);
        var ret = basicOps.Reset(value);
        return ret;
    }
}

public static class BuilderUpdaterExtensions
{
    extension<T>(NodeDataBuilder<T> builder)
        where T : class, INodeData<T>
    {
        /// <summary>
        /// Drops what the layers above gave. Updates of the same layer added after it don't run.
        /// </summary>
        public void Remove()
        {
            builder.AddUpdate(RemoveValueUpdater<T>.Instance);
        }

        public void AddUpdate(IUpdater<T> updater)
        {
            builder.Enable().UpdateActions
                .Add(updater);
        }

        public void AddUpdate(Func<IServiceProvider, T, T?> updateAction)
        {
            var update = new DelegateUpdater<T>(updateAction);
            builder.AddUpdate(update);
        }

        public void AddUpdate(Func<T, T?> updateAction)
        {
            builder.AddUpdate((sp, x) =>
            {
                _ = sp;
                return updateAction(x);
            });
        }

        public void AddUpdate(Action<T> updateAction)
        {
            builder.AddUpdate((sp, x) =>
            {
                _ = sp;
                updateAction(x);
                return x;
            });
        }
    }
}
