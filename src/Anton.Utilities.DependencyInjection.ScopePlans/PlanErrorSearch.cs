using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>A class that something other than the container creates, such as a command.</summary>
internal sealed record ExternalConsumer(Type Type, ImmutableArray<Type> Dependencies);

/// <summary>Collects the plan errors of every handler that can be reached through fork factories.</summary>
internal sealed class PlanErrorSearch(ScopePlanGraph graph)
{
    private readonly HashSet<ScopePlanIssue> _seen = [];
    private readonly ImmutableArray<ScopePlanIssue>.Builder _errors = ImmutableArray.CreateBuilder<ScopePlanIssue>();
    private readonly HashSet<Type> _visited = [];
    private readonly Queue<Type> _handlers = [];

    public ImmutableArray<ScopePlanIssue> Find(IEnumerable<ExternalConsumer> consumers)
    {
        foreach (var consumer in consumers)
        {
            CheckDependencies(consumer);
        }
        foreach (var service in graph.RegisteredServices())
        {
            var closure = graph.GetNode(service).Closure;
            EnqueueForks(closure);
        }
        while (_handlers.TryDequeue(out var handler))
        {
            var plan = graph.GetPlan(handler);
            CheckClosure(plan.Closure);
        }
        return _errors.ToImmutable();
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
            CheckClosure(info.Closure);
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

    private void CheckClosure(ScopeClosure closure)
    {
        foreach (var error in closure.Issues.Where(static i => i.IsError))
        {
            AddError(error);
        }
        EnqueueForks(closure);
    }

    private void EnqueueForks(ScopeClosure closure)
    {
        foreach (var handler in closure.Forks.Where(_visited.Add))
        {
            _handlers.Enqueue(handler);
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
