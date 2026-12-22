namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Whoever opens the scope disposes it.</summary>
public sealed class PlannedScope<THandler> : IAsyncDisposable
    where THandler : class
{
    private readonly OwnedScope _scope;

    internal PlannedScope(OwnedScope scope, THandler handler)
    {
        _scope = scope;
        Handler = handler;
    }

    public IServiceProvider Services => _scope.Services;

    /// <summary>
    /// Resolved before the scope is returned, so it never races the scope ending. The scope
    /// disposes it, whether the container or the scope itself created it, unless it is a singleton.
    /// </summary>
    public THandler Handler { get; }

    /// <summary>
    /// Ends the scope: open forks, then the services, then the resources. When the parent already
    /// ended this scope as a fork left open, the parent reports its failures instead.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        return _scope.DisposeAsync();
    }
}
