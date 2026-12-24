using Anton.Utilities.LayeredData.TreeEnumeration;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData;

/// <summary>Makes the built class of a config out of its merged layers.</summary>
public interface IDataMapper<in TFrom, out TTo>
{
    TTo Map(TFrom input);
}

/// <summary>How the current value of one type is read.</summary>
internal abstract class DataSource(Type type)
{
    public Type Type { get; } = type;
    public abstract object? Read(DataProvider provider, IServiceProvider services);
}

internal sealed class ConfigDataSource<T>() : DataSource(typeof(T))
    where T : class, INodeData<T>
{
    public override object? Read(DataProvider provider, IServiceProvider services)
    {
        var path = provider.CurrentPath(typeof(T));
        return path.ConstructValue(key: T.Key, serviceProvider: services);
    }
}

internal sealed class BuiltDataSource<TConfig, TBuilt>() : DataSource(typeof(TBuilt))
    where TConfig : class, INodeData<TConfig>
    where TBuilt : class
{
    public override object? Read(DataProvider provider, IServiceProvider services)
    {
        if (provider.Get<TConfig>() is not { } config)
        {
            return null;
        }

        var mapper = LayeredServices.Mapper<TConfig, TBuilt>(
            services: services,
            registrationMethod: TConfig.RegistrationMethod);
        return mapper.Map(config);
    }
}

internal sealed class DataSourceRegistry
{
    private readonly Dictionary<Type, DataSource> _sources = [];

    public DataSourceRegistry(IEnumerable<DataSource> sources)
    {
        foreach (var source in sources)
        {
            if (!_sources.TryAdd(key: source.Type, value: source))
            {
                throw new DuplicateLayeredDataException(source.Type);
            }
        }
    }

    public DataSource Get<T>() where T : class, ILayeredData
    {
        return _sources.GetValueOrDefault(typeof(T))
            ?? throw new LayeredDataNotRegisteredException(
                type: typeof(T),
                registrationMethod: T.RegistrationMethod);
    }
}

/// <summary>Reads configs and built classes for the marker of the current scope.</summary>
public sealed class DataProvider
{
    private readonly IMarkerDataHelper _helper;
    private readonly IServiceProvider _services;
    private readonly NodeDataKeyRegistry _keys;

    public DataProvider(IServiceProvider services, IMarkerDataHelper helper, NodeDataKeyRegistry keys)
    {
        _services = services;
        _helper = helper;
        _keys = keys;
    }

    /// <summary>
    /// Returns null when no layer of the current path sets the config. The marker itself is
    /// returned as is.
    /// </summary>
    public T? Get<T>() where T : class, ILayeredData
    {
        if (_helper.GetMarkerData(_services).Value is T marker)
        {
            return marker;
        }

        var source = Sources.Get<T>();
        return (T?) source.Read(provider: this, services: _services);
    }

    public object? GetUntyped(NodeDataKey key)
    {
        var descriptor = _keys.Get(key);
        return descriptor.Get(this);
    }

    private DataSourceRegistry Sources => _services.GetRequiredService<DataSourceRegistry>();

    internal void ThrowIfNotRegistered<T>() where T : class, ILayeredData => _ = Sources.Get<T>();

    internal NodePath CurrentPath(Type configType)
    {
        var marker = _helper.GetMarkerData(_services);
        return _helper.GetCurrentPath(marker) ?? throw new NoMatchingConfigurationPathException(configType);
    }
}

/// <summary>Reads one config, or one built class, for the marker of the current scope.</summary>
public sealed class DataProvider<T>
    where T : class, ILayeredData
{
    private readonly DataProvider _provider;

    public DataProvider(DataProvider provider)
    {
        provider.ThrowIfNotRegistered<T>();
        _provider = provider;
    }

    public T? Get() => _provider.Get<T>();
}
