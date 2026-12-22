using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

public static class ScopePlanServiceProviderExtensions
{
    /// <inheritdoc cref="OpenScopeAsync{THandler}(IServiceProvider, Action{ScopeInputs}, CancellationToken)"/>
    public static ValueTask<PlannedScope<THandler>> OpenScopeAsync<THandler>(
        this IServiceProvider services,
        CancellationToken cancellationToken)
        where THandler : notnull
    {
        return CreateOpener<THandler>(services)
            .OpenAsync(inputs: null, cancellationToken);
    }

    /// <summary>
    /// Opens a scope for one handler, such as for an action in a desktop app. The plan and the seeds
    /// are checked before any initializer runs. Whoever opens the scope disposes it.
    /// </summary>
    /// <remarks>
    /// The new scope is always independent, as with <c>CreateScope</c>: opened from the services of
    /// another scope, it inherits nothing from it and can outlive it. To inherit, inject
    /// <see cref="ScopeForkFactory{THandler}"/>. List the handler with
    /// <see cref="ScopePlanServiceCollectionExtensions.AddRootPlan"/> to have its plan checked in a test.
    /// </remarks>
    /// <param name="services">The root container, or the services of any scope.</param>
    /// <param name="inputs">Supplies the seeds.</param>
    public static ValueTask<PlannedScope<THandler>> OpenScopeAsync<THandler>(
        this IServiceProvider services,
        Action<ScopeInputs> inputs,
        CancellationToken cancellationToken)
        where THandler : notnull
    {
        return CreateOpener<THandler>(services)
            .OpenAsync(inputs, cancellationToken);
    }

    private static PlannedScopeOpener<THandler> CreateOpener<THandler>(IServiceProvider services)
        where THandler : notnull
    {
        return new(
            services.GetRequiredService<ScopePlan<THandler>>(),
            services.GetRequiredService<ScopePlanGraph>(),
            services.GetRequiredService<IServiceScopeFactory>(),
            parent: null);
    }
}
