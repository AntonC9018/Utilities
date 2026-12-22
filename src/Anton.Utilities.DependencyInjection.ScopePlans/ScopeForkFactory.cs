using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Opens forks of the scope it is resolved from. Resolved from a plain scope, there is nothing to inherit.</summary>
/// <remarks>
/// A fork inherits the parent's seeds and initialized values by reference. Seeds the caller
/// supplies replace inherited ones, and the initialized values built from a replaced seed are loaded
/// again. One that may depend on it, through dependencies the plan cannot see, is loaded again too;
/// registering those dependencies by class instead of a lambda avoids that. A seed the parent did not
/// have replaces nothing.
/// </remarks>
[ScopeInfrastructure]
public abstract class ScopeForkFactory<THandler>
    where THandler : notnull
{
    private protected ScopeForkFactory()
    {
    }

    public abstract ScopePlan Plan { get; }

    /// <summary>
    /// The fork is registered with its parent first, so a parent that starts ending meanwhile
    /// waits for it to settle. The plan and the seeds are checked before any initializer runs.
    /// </summary>
    public abstract ValueTask<PlannedScope<THandler>> OpenAsync(
        Action<ScopeInputs>? supply,
        CancellationToken cancellationToken);
}

/// <summary>Created by the container, which needs a public constructor; the base keeps its parameters internal.</summary>
internal sealed class ContainerScopeForkFactory<THandler>(
    ScopePlan<THandler> plan,
    ScopePlanGraph graph,
    ScopeState current,
    IServiceScopeFactory scopes)
    : ScopeForkFactory<THandler>
    where THandler : notnull
{
    private readonly PlannedScopeOpener<THandler> _opener = new(plan, graph, scopes, parent: current);

    public override ScopePlan Plan => plan.Plan;

    public override ValueTask<PlannedScope<THandler>> OpenAsync(
        Action<ScopeInputs>? supply,
        CancellationToken cancellationToken)
    {
        return _opener.OpenAsync(supply, cancellationToken);
    }
}
