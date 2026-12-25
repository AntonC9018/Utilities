using Anton.Utilities.Layers;
using Anton.Utilities.Trees;

namespace Anton.Utilities.ScopedConfigs;

/// <summary>
/// A config or a built class that a scope can read. Generated for both.
/// </summary>
public interface ILayeredData<TSelf> where TSelf : class, ILayeredData<TSelf>
{
    /// <summary>Called through <see cref="DataProvider.Get{T}"/>.</summary>
    static abstract TSelf? Read(DataProvider provider);
}

/// <summary>Reads configs and built classes for the marker of the current scope.</summary>
public sealed class DataProvider(
    IServiceProvider services,
    IMarkerDataHelper helper,
    NodeDataKeyRegistry keys)
{
    /// <summary>
    /// Returns null when no layer of the current path sets the config. The marker itself is
    /// returned as is.
    /// </summary>
    public T? Get<T>() where T : class, ILayeredData<T> => T.Read(this);

    /// <summary>
    /// The same as <see cref="Get{T}"/>, for generic code that only knows that it has a config.
    /// </summary>
    public T? GetConfig<T>() where T : class, INodeData<T>
    {
        var marker = helper.GetMarkerData(services);
        if (marker.Value is T ret)
        {
            return ret;
        }

        if (helper.GetCurrentPath(marker) is not { } path)
        {
            throw new NoMatchingConfigurationPathException(typeof(T));
        }

        var value = path.ConstructValue<T>(services);
        return value;
    }

    /// <summary>For a config known only by its key. Its project has to be registered.</summary>
    public object? GetUntyped(NodeDataKey key)
    {
        var descriptor = keys.Get(key);
        return descriptor.Accept(new UntypedReader(this));
    }

    private sealed class UntypedReader(DataProvider provider) : INodeDataVisitor<object?>
    {
        public object? Visit<T>(NodeDataKey<T> key) where T : class, INodeData<T> => provider.GetConfig<T>();
    }
}

/// <summary>Reads one config, or one built class, for the marker of the current scope.</summary>
public sealed class DataProvider<T>(DataProvider provider)
    where T : class, ILayeredData<T>
{
    public T? Get() => provider.Get<T>();
}
