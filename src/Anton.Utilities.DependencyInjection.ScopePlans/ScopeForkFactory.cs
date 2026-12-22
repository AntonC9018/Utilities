using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Opens forks of the scope it is resolved from. Resolved from a plain scope, there is nothing to inherit.</summary>
/// <remarks>
/// A fork inherits the parent's seeds and initialized values by reference. Seeds the caller
/// supplies replace inherited ones, and the initialized values built from a replaced seed are loaded
/// again. One that may depend on it, through dependencies the plan cannot see, is loaded again too;
/// registering those dependencies by class instead of a lambda avoids that. A seed the parent did not
/// have replaces nothing.
/// <para>
/// A plain scope must be disposed asynchronously, because its forks are, so create it with
/// <c>CreateAsyncScope</c>.
/// </para>
/// </remarks>
[ScopeInfrastructure]
public abstract class ScopeForkFactory<THandler>
    where THandler : class
{
    private protected ScopeForkFactory()
    {
    }

    public abstract ScopePlan Plan { get; }

    /// <inheritdoc cref="OpenAsync(Action{ScopeInputs}, CancellationToken)"/>
    public ValueTask<PlannedScope<THandler>> OpenAsync(CancellationToken cancellationToken)
    {
        return OpenForkAsync(inputs: null, cancellationToken);
    }

    /// <summary>
    /// Opens a fork, which whoever opens it disposes. It is registered with its parent first, so a
    /// parent that starts ending meanwhile waits for it to settle. The plan and the seeds are checked
    /// before any initializer runs.
    /// </summary>
    /// <param name="inputs">Supplies the seeds that the fork does not inherit, or that it replaces.</param>
    public ValueTask<PlannedScope<THandler>> OpenAsync(
        Action<ScopeInputs> inputs,
        CancellationToken cancellationToken)
    {
        return OpenForkAsync(inputs, cancellationToken);
    }

    private protected abstract ValueTask<PlannedScope<THandler>> OpenForkAsync(
        Action<ScopeInputs>? inputs,
        CancellationToken cancellationToken);
}

/// <summary>Created by the container, which needs a public constructor; the base keeps its parameters internal.</summary>
internal sealed class ContainerScopeForkFactory<THandler>(
    ScopePlan<THandler> plan,
    ScopePlanGraph graph,
    ScopeState current,
    IServiceScopeFactory scopes)
    : ScopeForkFactory<THandler>
    where THandler : class
{
    private readonly PlannedScopeOpener<THandler> _opener = new(plan, graph, scopes, parent: current);

    public override ScopePlan Plan => plan.Plan;

    private protected override ValueTask<PlannedScope<THandler>> OpenForkAsync(
        Action<ScopeInputs>? inputs,
        CancellationToken cancellationToken)
    {
        return _opener.OpenAsync(inputs, cancellationToken);
    }
}
