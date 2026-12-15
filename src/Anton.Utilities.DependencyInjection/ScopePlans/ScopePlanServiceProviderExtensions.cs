using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

public static class ScopePlanServiceProviderExtensions
{
    /// <summary>
    /// Opens a scope for one handler from the root container, such as for an action in a desktop app.
    /// It inherits nothing; to open a scope from another scope, inject <see cref="ScopeForkFactory{THandler}"/>.
    /// The plan and the seeds are checked before any initializer runs. Whoever opens the scope disposes it.
    /// </summary>
    public static ValueTask<PlannedScope<THandler>> OpenScopeAsync<THandler>(
        this IServiceProvider root,
        Action<ScopeInputs>? inputs,
        CancellationToken cancellationToken)
        where THandler : notnull
    {
        var opener = new PlannedScopeOpener<THandler>(
            root.GetRequiredService<ScopePlan<THandler>>(),
            root.GetRequiredService<ScopePlanGraph>(),
            root.GetRequiredService<IServiceScopeFactory>(),
            parent: null);
        return opener.OpenAsync(inputs, cancellationToken);
    }
}
