using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

public sealed record ScopePlanStep(Type Value, Type Initializer);

/// <summary>What a handler needs from its scope, worked out from constructors without creating anything.</summary>
public sealed class ScopePlan
{
    internal ScopePlan(Type root, ScopeClosure closure, ScopeValueCatalog values)
    {
        Root = root;
        Closure = closure;
        Steps = [.. closure.InitializedValues.Select(v => StepOf(v, values))];
        Errors = [.. closure.Issues.Where(static i => i.IsError)];
        Warnings = [.. closure.Issues.Where(static i => !i.IsError)];
    }

    internal ScopeClosure Closure { get; }

    public Type Root { get; }
    public ImmutableArray<ScopeNode> Seeds => Closure.Seeds;

    /// <summary>Initializers in run order: dependencies first, then constructor order.</summary>
    public ImmutableArray<ScopePlanStep> Steps { get; }

    public ImmutableArray<ScopePlanIssue> Errors { get; }
    public ImmutableArray<ScopePlanIssue> Warnings { get; }

    private static ScopePlanStep StepOf(Type value, ScopeValueCatalog values)
    {
        var initializer = values.InitializerOf(ScopeNode.Unkeyed(value));
        return new(Value: value, Initializer: initializer);
    }
}

/// <summary>
/// The plan of one handler, resolved from the container. Tests should normally use
/// <see cref="ScopePlanServiceCollectionExtensions.FindPlanErrors"/>, which needs no container.
/// </summary>
public abstract class ScopePlan<THandler>
    where THandler : class
{
    private protected ScopePlan()
    {
    }

    public abstract ScopePlan Plan { get; }
}

/// <summary>Created by the container, which needs a public constructor; the base keeps its parameters internal.</summary>
internal sealed class ContainerScopePlan<THandler>(ScopePlanGraph graph) : ScopePlan<THandler>
    where THandler : class
{
    private ScopePlan? _plan;

    public override ScopePlan Plan => _plan ??= graph.GetPlan(typeof(THandler));
}
