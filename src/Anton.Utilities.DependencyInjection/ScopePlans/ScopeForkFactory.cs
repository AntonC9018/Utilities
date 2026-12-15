using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Opens forks of the scope it is resolved from. Resolved from a plain scope, there is nothing to inherit.</summary>
/// <remarks>
/// A fork inherits the parent's seeds and initialized values by reference. Seeds the caller
/// supplies replace inherited ones; an initialized value is rebuilt when one of its seeds was
/// replaced, or when it is built through dependencies the plan cannot see.
/// </remarks>
[ScopeInfrastructure]
public sealed class ScopeForkFactory<THandler>(
    ScopePlan<THandler> plan,
    ScopePlanGraph graph,
    ScopeState current,
    IServiceScopeFactory scopes)
    where THandler : notnull
{
    private readonly PlannedScopeOpener<THandler> _opener = new(plan, graph, scopes, parent: current);

    public ScopePlan Plan => plan.Plan;

    /// <summary>
    /// The fork is registered with its parent first, so a parent that starts ending meanwhile
    /// waits for it to settle. The plan and the seeds are checked before any initializer runs.
    /// </summary>
    public ValueTask<PlannedScope<THandler>> OpenAsync(
        Action<ScopeInputs>? supply,
        CancellationToken cancellationToken)
    {
        return _opener.OpenAsync(supply, cancellationToken);
    }
}
