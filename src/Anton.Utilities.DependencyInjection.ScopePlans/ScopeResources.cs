namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>
/// Resources close when their scope ends, after its forks, so forks that borrowed values built on
/// them never see them closed. An initializer adds its resource here and returns a non-disposable
/// value that uses it.
/// </summary>
[ScopeInfrastructure]
public sealed class ScopeResources
{
    private readonly Lock _lock = new();
    private readonly List<object> _resources = [];
    private bool _closed;

    internal ScopeResources()
    {
    }

    /// <summary>
    /// Takes ownership of <paramref name="resource"/>; the last one added is closed first. Once the
    /// scope has closed its resources this throws, and the caller still owns the resource.
    /// </summary>
    public T AddAsyncDisposable<T>(T resource)
        where T : IAsyncDisposable
    {
        Own(resource);
        return resource;
    }

    /// <summary>
    /// Like <see cref="AddAsyncDisposable"/>. A resource that is also <see cref="IAsyncDisposable"/> is
    /// closed asynchronously.
    /// </summary>
    public T AddDisposable<T>(T resource)
        where T : IDisposable
    {
        Own(resource);
        return resource;
    }

    private void Own(object resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        lock (_lock)
        {
            if (_closed)
            {
                throw new ScopeResourcesClosedException(resource.GetType());
            }
            _resources.Add(resource);
        }
    }

    internal async ValueTask CloseAsync(CleanupFailures failures)
    {
        object[] resources;
        lock (_lock)
        {
            _closed = true;
            resources = [.. _resources];
            _resources.Clear();
        }
        for (int i = resources.Length - 1; i >= 0; i--)
        {
            var resource = resources[i];
            await failures.Run(() => Disposal.DisposeAsync(resource));
        }
    }
}
