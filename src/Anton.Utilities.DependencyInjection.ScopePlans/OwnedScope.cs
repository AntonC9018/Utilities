using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>
/// A container scope with one owner, which ends everything in it through <see cref="ScopeState.EndAsync"/>:
/// open forks, then an object it activated, then the services, then the resources.
/// </summary>
internal sealed class OwnedScope : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;

    /// <summary>The container does not track what it did not register, so this scope disposes it.</summary>
    private object? _activated;

    private OwnedScope(AsyncServiceScope scope, ScopeState state)
    {
        _scope = scope;
        State = state;
        state.UseServicesTeardown(DisposeServicesAsync);
    }

    public static OwnedScope Create(IServiceScopeFactory scopes)
    {
        var scope = scopes.CreateAsyncScope();
        try
        {
            var state = scope.ServiceProvider.GetRequiredService<ScopeState>();
            return new(scope, state);
        }
        catch
        {
            // Nothing was created in the scope yet, so there is nothing to dispose asynchronously.
            scope.Dispose();
            throw;
        }
    }

    public ScopeState State { get; }

    public IServiceProvider Services => _scope.ServiceProvider;

    /// <summary>Called at most once. An unregistered <typeparamref name="T"/> is created here and owned by this scope.</summary>
    public T GetOrActivate<T>()
        where T : notnull
    {
        if (Services.GetService<T>() is { } registered)
        {
            return registered;
        }
        var activated = ActivatorUtilities.CreateInstance<T>(Services);
        _activated = activated;
        return activated;
    }

    /// <summary>
    /// Ends the scope; only the request that starts the ending reports its failure. When the parent
    /// already ended this scope as a fork left open, the parent reports it instead.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await State.EndAsync().ThrowIfStartedHereAndFailed();
    }

    private async ValueTask DisposeServicesAsync(CleanupFailures failures)
    {
        await failures.Run(DisposeActivatedAsync);
        await failures.Run(_scope.DisposeAsync);
    }

    private async ValueTask DisposeActivatedAsync()
    {
        switch (_activated)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync();
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }
}
