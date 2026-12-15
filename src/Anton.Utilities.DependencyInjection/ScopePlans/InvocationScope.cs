using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>
/// A plain scope that workflows are opened from, such as the scope of one command run.
/// Ending it ends the forks opened from it, then its services, then its resources, even when
/// disposing one of its services fails.
/// </summary>
public sealed class InvocationScope : IAsyncDisposable
{
    private readonly OwnedScope _scope;

    private InvocationScope(OwnedScope scope, Action<ScopeInputs>? sharedInputs)
    {
        _scope = scope;
        _scope.State.SharedInputs = sharedInputs;
    }

    public static async ValueTask<InvocationScope> OpenAsync(IServiceProvider root)
    {
        return await OpenAsync(root, sharedInputs: null);
    }

    /// <param name="root">The root container.</param>
    /// <param name="sharedInputs">
    /// Supplies seeds to every scope opened directly from this one. It runs each time one opens,
    /// before the inputs passed by hand, which replace its values.
    /// </param>
    public static ValueTask<InvocationScope> OpenAsync(IServiceProvider root, Action<ScopeInputs>? sharedInputs)
    {
        var scopes = root.GetRequiredService<IServiceScopeFactory>();
#pragma warning disable CA2000 // The caller disposes the returned scope.
        var scope = new InvocationScope(OwnedScope.Create(scopes), sharedInputs);
#pragma warning restore CA2000
        return ValueTask.FromResult(scope);
    }

    public IServiceProvider Services => _scope.Services;

    /// <summary>Ends the scope; only the first call reports its failure.</summary>
    public ValueTask DisposeAsync()
    {
        return _scope.DisposeAsync();
    }
}
