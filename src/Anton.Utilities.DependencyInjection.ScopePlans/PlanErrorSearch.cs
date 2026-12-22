using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>A class that something other than the container creates, such as a command.</summary>
internal sealed record ExternalConsumer(Type Type, ImmutableArray<Type> Dependencies);

/// <summary>A handler that is opened without a fork factory the plan could find it through.</summary>
internal sealed record RootPlan(Type Handler);

/// <summary>Collects the plan errors of every handler that can be opened, as far as the plan can tell.</summary>
internal sealed class PlanErrorSearch(ScopePlanGraph graph)
{
    private readonly HashSet<ScopePlanIssue> _seen = [];
    private readonly ImmutableArray<ScopePlanIssue>.Builder _errors = ImmutableArray.CreateBuilder<ScopePlanIssue>();
    private readonly List<Type> _handlers = [];

    public ImmutableArray<ScopePlanIssue> Find(IEnumerable<ExternalConsumer> consumers, IEnumerable<RootPlan> roots)
    {
        foreach (var consumer in consumers)
        {
            CheckDependencies(consumer);
        }
        foreach (var service in graph.RegisteredServices())
        {
            AddForksOf(service);
            // Its other registrations too, which only a collection resolves.
            var collection = typeof(IEnumerable<>).MakeGenericType(service.Type);
            AddForksOf(new(collection, service.Key));
        }
        _handlers.AddRange(roots.Select(r => r.Handler));
        foreach (var plan in graph.PlansReachableFrom(_handlers))
        {
            AddErrors(plan.Closure);
        }
        return _errors.ToImmutable();
    }

    private void AddForksOf(ScopeNode node)
    {
        var closure = graph.GetNode(node).Closure;
        _handlers.AddRange(closure.Forks);
    }

    private void CheckDependencies(ExternalConsumer consumer)
    {
        var subject = ScopeNode.Unkeyed(consumer.Type);
        foreach (var dependency in consumer.Dependencies)
        {
            var node = ScopeNode.Unkeyed(dependency);
            var info = graph.GetNode(node);
            if (info.Kind == ScopeNodeKind.Missing)
            {
                AddError(new(ScopePlanIssueKind.MissingRegistration, subject, [node]));
            }
            AddErrors(info.Closure);
            _handlers.AddRange(info.Closure.Forks);
            foreach (var value in ScopeValuesIn(info.Closure))
            {
                AddError(new(ScopePlanIssueKind.OutsidePlannedScope, subject, [value]));
            }
        }
    }

    private static IEnumerable<ScopeNode> ScopeValuesIn(ScopeClosure closure)
    {
        var initialized = closure.InitializedValues.Select(ScopeNode.Unkeyed);
        return closure.Seeds.Concat(initialized);
    }

    private void AddErrors(ScopeClosure closure)
    {
        foreach (var error in closure.Issues.Where(static i => i.IsError))
        {
            AddError(error);
        }
    }

    private void AddError(ScopePlanIssue error)
    {
        if (_seen.Add(error))
        {
            _errors.Add(error);
        }
    }
}
