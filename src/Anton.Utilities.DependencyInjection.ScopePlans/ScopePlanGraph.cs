using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

internal enum ScopeNodeKind
{
    Seed,
    Derived,
    Initialized,

    Service,

    /// <summary>A singleton cannot depend on scoped values, so the plan does not walk into it.</summary>
    Singleton,

    Collection,

    /// <summary>Scope-plan or container infrastructure that needs nothing from the scope.</summary>
    Infrastructure,

    ServiceLocator,
    Lambda,
    Missing,
}

internal sealed record ScopeNodeInfo(ScopeNode Node, ScopeNodeKind Kind, ImmutableArray<ScopeNode> Inputs, ScopeClosure Closure);

/// <summary>
/// One node per (type, key) with a memoized closure, so plans of different workflows share common
/// subgraphs. Assumes scope validation: singletons never depend on scoped services.
/// </summary>
internal sealed class ScopePlanGraph
{
    private readonly ServiceIndex _index;
    private readonly HashSet<Type> _hiddenNeedOwners;
    private readonly Dictionary<ScopeNode, ScopeNodeInfo> _nodes = [];
    private readonly Dictionary<Type, ScopePlan> _plans = [];
    private readonly Lock _lock = new();

    /// <summary>
    /// Indexes <paramref name="services"/> now and does not keep the collection. A value whose
    /// registration was removed or replaced by ordinary collection edits is planned as whatever
    /// now provides it.
    /// </summary>
    public ScopePlanGraph(
        IServiceCollection services,
        IEnumerable<ScopeValueRegistration> values,
        IEnumerable<HiddenNeed> hiddenNeeds)
    {
        _index = new(services);
        var effective = new EffectiveDescriptors(services);
        ImmutableArray<ScopeValueRegistration> allValues = [.. values];
        Values = new(allValues.Where(effective.Provide), hiddenNeeds);
        _hiddenNeedOwners = HiddenNeedOwners(services, allValues);
    }

    /// <summary>
    /// The types whose own code can have hidden needs: every implementation, open generics as
    /// registered, and every service that a lambda of the app builds. Not singletons, where plans stop.
    /// </summary>
    /// <param name="values">Also those that ordinary edits of the collection overrode, whose lambdas remain.</param>
    private static HashSet<Type> HiddenNeedOwners(
        IServiceCollection services,
        ImmutableArray<ScopeValueRegistration> values)
    {
        var ownedByValues = values.SelectMany(v => v.OwnedDescriptors).ToHashSet();
        var owners = new HashSet<Type>();
        foreach (var descriptor in services.Where(d => d.Lifetime != ServiceLifetime.Singleton))
        {
            var registration = IndexedService.Of(descriptor, order: 0);
            if (registration.Implementation is { } implementation)
            {
                owners.Add(implementation);
            }
            else if (registration.ForwardedTo is null && !ownedByValues.Contains(descriptor))
            {
                owners.Add(descriptor.ServiceType);
            }
        }
        return owners;
    }

    private bool OwnsHiddenNeeds(Type type)
    {
        if (_hiddenNeedOwners.Contains(type))
        {
            return true;
        }
        if (type.IsConstructedGenericType && _hiddenNeedOwners.Contains(type.GetGenericTypeDefinition()))
        {
            return true;
        }
        return false;
    }

    public ScopeValueCatalog Values { get; }

    public IEnumerable<ScopeNode> RegisteredServices()
    {
        return _index.ClosedServices();
    }

    public ScopePlan GetPlan(Type root)
    {
        lock (_lock)
        {
            if (_plans.TryGetValue(root, out var existing))
            {
                return existing;
            }
            var closure = new Walk(this).VisitRoot(ScopeNode.Unkeyed(root));
            var plan = new ScopePlan(root, closure, Values);
            _plans[root] = plan;
            return plan;
        }
    }

    /// <summary>
    /// The plans of <paramref name="handlers"/> and of every handler that can be opened from them
    /// through fork factories, each once.
    /// </summary>
    public IEnumerable<ScopePlan> PlansReachableFrom(IEnumerable<Type> handlers)
    {
        var queue = new Queue<Type>(handlers);
        var visited = new HashSet<Type>();
        while (queue.TryDequeue(out var handler))
        {
            if (!visited.Add(handler))
            {
                continue;
            }
            var plan = GetPlan(handler);
            foreach (var fork in plan.Closure.Forks)
            {
                queue.Enqueue(fork);
            }
            yield return plan;
        }
    }

    /// <summary>
    /// Whether <paramref name="handler"/>, or a handler that can be opened from it, needs
    /// <paramref name="seed"/>, or hides what it needs.
    /// </summary>
    public bool MayNeedSeed(Type handler, ScopeNode seed)
    {
        return PlansReachableFrom([handler])
            .Any(p => p.Closure.IsOpaque || p.Closure.Seeds.Contains(seed));
    }

    public ScopeNodeInfo GetNode(ScopeNode node)
    {
        lock (_lock)
        {
            if (!_nodes.ContainsKey(node))
            {
                new Walk(this).Visit(node);
            }
            return _nodes[node];
        }
    }

    /// <param name="Problems">Problems of the node itself, rather than of an input.</param>
    private readonly record struct NodeDescription(
        ScopeNodeKind Kind,
        ImmutableArray<ScopeNode> Inputs,
        ImmutableArray<ScopePlanIssue> Problems);

    /// <summary>What an implementation, factory or initializer takes, and why it cannot be created.</summary>
    private readonly record struct Creation(ImmutableArray<ScopeNode> Inputs, ImmutableArray<ScopePlanIssue> Problems);

    private sealed class WalkEntry(ScopeNode node, NodeDescription description, int index)
    {
        public ScopeNode Node => node;
        public NodeDescription Description => description;
        public int Index { get; } = index;

        /// <summary>The smallest index reachable from this node among nodes not yet memoized.</summary>
        public int LowLink { get; set; } = index;
    }

    /// <summary>
    /// One depth-first walk (Tarjan's algorithm). Each strongly connected component is memoized
    /// once it is complete, so every node is expanded once and its closure never depends on which
    /// root reached it first. A component with a cycle is one error, and its members share one
    /// closure, because each reaches the others. Members are ordered by registration, so the
    /// reported cycle never depends on which root reached it first.
    /// </summary>
    private sealed class Walk(ScopePlanGraph graph)
    {
        private readonly ConstructorReader _constructors = new(graph.CanResolve);
        private readonly Dictionary<ScopeNode, WalkEntry> _entries = [];
        private readonly Stack<WalkEntry> _component = new();

        /// <summary>
        /// Plans a workflow root. A root may be a concrete type that is not registered: it is then
        /// activated from its constructor, but that node is not memoized, because for every other
        /// consumer the type stays missing. The result therefore never depends on planning order.
        /// </summary>
        public ScopeClosure VisitRoot(ScopeNode root)
        {
            var description = Describe(root);
            if (description.Kind != ScopeNodeKind.Missing)
            {
                if (!graph._nodes.ContainsKey(root))
                {
                    Connect(root, description);
                }
                return ReportOpaqueRoot(graph._nodes[root]);
            }
            var creation = CreationOf(root.Type, _constructors.ReadActivated(root.Type));
            var activated = new NodeDescription(ScopeNodeKind.Service, creation.Inputs, creation.Problems);
            foreach (var input in activated.Inputs)
            {
                Visit(input);
            }
            var builder = new ScopeClosureBuilder();
            AddExpansion(root, activated, builder, members: []);
            return builder.Build();
        }

        /// <summary>Consumers report their opaque inputs, and a root has none to do it.</summary>
        private static ScopeClosure ReportOpaqueRoot(ScopeNodeInfo root)
        {
            var builder = new ScopeClosureBuilder();
            builder.AddInput(root.Closure);
            if (ProblemOfNeeding(root.Kind) is { } kind)
            {
                builder.AddIssue(new(kind, root.Node, Related: []));
            }
            return builder.Build();
        }

        public ScopeClosure Visit(ScopeNode node)
        {
            if (!graph._nodes.ContainsKey(node))
            {
                Connect(node, Describe(node));
            }
            return graph._nodes[node].Closure;
        }

        private WalkEntry Connect(ScopeNode node, NodeDescription description)
        {
            var entry = new WalkEntry(node, description, _entries.Count);
            _entries[node] = entry;
            _component.Push(entry);
            foreach (var input in entry.Description.Inputs)
            {
                if (graph._nodes.ContainsKey(input))
                {
                    continue;
                }
                // A visited node that is not memoized is still on the component stack.
                var reached = _entries.TryGetValue(input, out var visited)
                    ? visited
                    : Connect(input, Describe(input));
                entry.LowLink = Math.Min(entry.LowLink, reached.LowLink);
            }
            if (entry.LowLink == entry.Index)
            {
                MemoizeComponent(PopComponent(entry));
            }
            return entry;
        }

        private List<WalkEntry> PopComponent(WalkEntry root)
        {
            var members = new List<WalkEntry>();
            WalkEntry member;
            do
            {
                member = _component.Pop();
                members.Add(member);
            }
            while (member != root);
            return members;
        }

        private void MemoizeComponent(List<WalkEntry> component)
        {
            var members = component.Select(m => m.Node).ToHashSet();
            var only = component[0];
            var isCycle = component.Count > 1 || only.Description.Inputs.Contains(only.Node);
            var ordered = component
                .OrderBy(m => graph._index.PositionOf(m.Node))
                .ThenBy(m => CanonicalName(m.Node), StringComparer.Ordinal)
                .ToList();
            var builder = new ScopeClosureBuilder();
            foreach (var member in ordered)
            {
                AddExpansion(member.Node, member.Description, builder, members);
            }
            if (isCycle)
            {
                var cycle = CycleIssue(ordered[0].Node, members);
                builder.AddIssue(cycle);
            }
            var closure = builder.Build();
            foreach (var member in component)
            {
                var description = member.Description;
                graph._nodes[member.Node] = new(member.Node, description.Kind, description.Inputs, closure);
            }
        }

        /// <summary>Adds what <paramref name="node"/> needs from outside its component, then its own part.</summary>
        private void AddExpansion(
            ScopeNode node,
            NodeDescription description,
            ScopeClosureBuilder builder,
            HashSet<ScopeNode> members)
        {
            foreach (var input in description.Inputs)
            {
                if (members.Contains(input))
                {
                    continue;
                }
                builder.AddInput(graph._nodes[input].Closure);
                ReportInput(consumer: node, input: input, builder: builder);
            }
            AddOwn(node, description, builder);
        }

        private ScopePlanIssue CycleIssue(ScopeNode start, HashSet<ScopeNode> members)
        {
            var previous = new Dictionary<ScopeNode, ScopeNode>();
            var queue = new Queue<ScopeNode>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var current))
            {
                foreach (var input in _entries[current].Description.Inputs)
                {
                    if (input == start)
                    {
                        var path = PathTo(last: current, start: start, previous: previous);
                        return new(ScopePlanIssueKind.Cycle, start, path);
                    }
                    if (members.Contains(input) && previous.TryAdd(input, current))
                    {
                        queue.Enqueue(input);
                    }
                }
            }
            throw new CyclePathNotFoundException(start);
        }

        private static ImmutableArray<ScopeNode> PathTo(
            ScopeNode last,
            ScopeNode start,
            Dictionary<ScopeNode, ScopeNode> previous)
        {
            var reversed = new List<ScopeNode> { start, last };
            for (var node = last; node != start; node = previous[node])
            {
                reversed.Add(previous[node]);
            }
            reversed.Reverse();
            return [.. reversed];
        }

        /// <summary>Breaks ties between nodes registered together, such as closed generics of one registration.</summary>
        private static string CanonicalName(ScopeNode node)
        {
            return $"{node.Type.AssemblyQualifiedName}|{node.Key?.GetType().AssemblyQualifiedName}|{node.Key}";
        }

        private NodeDescription Describe(ScopeNode node)
        {
            if (graph.Values.Find(node) is { } value)
            {
                return DescribeValue(value);
            }
            if (ContainerServices.KindOf(node) is { } containerKind)
            {
                return WithoutInputs(containerKind);
            }
            // Like any other service, a collection registered as itself is not built from its elements.
            bool isRegistered = graph._index.Find(node).Source != ServiceSource.Missing;
            if (!isRegistered && TryGetCollectionElement(node: node, element: out var element))
            {
                return DescribeCollection(collection: node, element: element);
            }
            return DescribeService(node);
        }

        private static NodeDescription WithoutInputs(ScopeNodeKind kind)
        {
            return new(kind, Inputs: [], Problems: []);
        }

        private NodeDescription DescribeValue(ScopeValueRegistration value)
        {
            var kind = value.Kind switch
            {
                ScopeValueKind.Seed => ScopeNodeKind.Seed,
                ScopeValueKind.Initialized => ScopeNodeKind.Initialized,
                _ => ScopeNodeKind.Derived,
            };
            if (value.FactoryOrInitializer is not { } producer)
            {
                return new(kind, Inputs: [], HiddenNeedsOfASuppliedValue(value.Node));
            }
            var creation = RegisteredCreation(value.Node, producer);
            return new(kind, creation.Inputs, creation.Problems);
        }

        private NodeDescription DescribeService(ScopeNode node)
        {
            var recipe = graph._index.Find(node);
            switch (recipe.Source)
            {
                case ServiceSource.Missing:
                    return WithoutInputs(ScopeNodeKind.Missing);
                case ServiceSource.BrokenConstraint:
                    var problem = new ScopePlanIssue(ScopePlanIssueKind.BrokenConstraint, node, Related: []);
                    return new(ScopeNodeKind.Service, Inputs: [], [problem]);
                case ServiceSource.Singleton:
                    return WithoutInputs(ScopeNodeKind.Singleton);
                case ServiceSource.Lambda:
                    // A lambda has no implementation type, so its hidden needs are keyed by the service.
                    return new(ScopeNodeKind.Lambda, HiddenNeeds(node.Type), Problems: []);
                case ServiceSource.Forwarded:
                    var target = ScopeNode.Unkeyed(recipe.Target!);
                    return new(ScopeNodeKind.Service, [target], MisplacedHiddenNeeds(service: node, provider: target));
                default:
                    var creation = RegisteredCreation(node, recipe.Target!);
                    return new(ScopeNodeKind.Service, creation.Inputs, creation.Problems);
            }
        }

        private NodeDescription DescribeCollection(ScopeNode collection, ScopeNode element)
        {
            if (ContainerServices.KindOf(element) == ScopeNodeKind.Infrastructure)
            {
                return new(ScopeNodeKind.Collection, [element], Problems: []);
            }
            var inputs = new List<ScopeNode>();
            var problems = new List<ScopePlanIssue>();
            // A scope value is its type's last registration; its own node has its seeds and initializers.
            bool isScopeValue = graph.Values.Find(element) is not null;
            if (isScopeValue)
            {
                inputs.Add(element);
            }
            foreach (var recipe in graph._index.FindEach(element, exceptLastExact: isScopeValue))
            {
                switch (recipe.Source)
                {
                    case ServiceSource.Lambda:
                        problems.Add(new(ScopePlanIssueKind.LambdaRegistration, collection, [element]));
                        inputs.AddRange(HiddenNeeds(element.Type));
                        break;
                    case ServiceSource.Forwarded:
                        var target = ScopeNode.Unkeyed(recipe.Target!);
                        inputs.Add(target);
                        problems.AddRange(MisplacedHiddenNeeds(service: element, provider: target));
                        break;
                    case ServiceSource.Type:
                        var creation = RegisteredCreation(element, recipe.Target!);
                        inputs.AddRange(creation.Inputs);
                        problems.AddRange(creation.Problems);
                        break;
                }
            }
            ImmutableArray<ScopeNode> distinctInputs = [.. inputs.Distinct()];
            return new(ScopeNodeKind.Collection, distinctInputs, [.. problems]);
        }

        // Problems are reported by the consumer, so every consumer of a shared missing or
        // opaque node is named.
        private void ReportInput(ScopeNode consumer, ScopeNode input, ScopeClosureBuilder builder)
        {
            var info = graph._nodes[input];
            if (ProblemOfNeeding(info.Kind) is { } kind)
            {
                builder.AddIssue(new(kind, consumer, [input]));
            }
        }

        private static ScopePlanIssueKind? ProblemOfNeeding(ScopeNodeKind kind)
        {
            return kind switch
            {
                ScopeNodeKind.Missing => ScopePlanIssueKind.MissingRegistration,
                ScopeNodeKind.ServiceLocator => ScopePlanIssueKind.ServiceLocator,
                ScopeNodeKind.Lambda => ScopePlanIssueKind.LambdaRegistration,
                _ => null,
            };
        }

        private static void AddOwn(ScopeNode node, NodeDescription description, ScopeClosureBuilder builder)
        {
            foreach (var problem in description.Problems)
            {
                builder.AddIssue(problem);
            }
            switch (description.Kind)
            {
                case ScopeNodeKind.Seed:
                    RejectDisposableType(node, builder);
                    builder.AddSeed(node);
                    break;
                case ScopeNodeKind.Derived:
                    RejectDisposableType(node, builder);
                    break;
                case ScopeNodeKind.Initialized:
                    RejectDisposableType(node, builder);
                    builder.AddInitializedValue(node.Type); // after its inputs
                    break;
                case ScopeNodeKind.Infrastructure when ContainerServices.ForkedHandlerOf(node.Type) is { } handler:
                    builder.AddFork(handler);
                    break;
            }
        }

        private static void RejectDisposableType(ScopeNode node, ScopeClosureBuilder builder)
        {
            bool isDisposable = typeof(IDisposable).IsAssignableFrom(node.Type)
                || typeof(IAsyncDisposable).IsAssignableFrom(node.Type);
            if (isDisposable)
            {
                builder.AddIssue(new(ScopePlanIssueKind.DisposableValue, node, []));
            }
        }

        /// <param name="service">The service or scope value that <paramref name="implementation"/> provides.</param>
        private Creation RegisteredCreation(ScopeNode service, Type implementation)
        {
            var creation = CreationOf(implementation, _constructors.ReadRegistered(implementation, service.Key));
            var misplaced = MisplacedHiddenNeeds(service: service, provider: ScopeNode.Unkeyed(implementation));
            return new(creation.Inputs, [.. creation.Problems, .. misplaced]);
        }

        /// <summary>Hidden needs belong to the class whose code has them, so naming its service does nothing.</summary>
        private ImmutableArray<ScopePlanIssue> MisplacedHiddenNeeds(ScopeNode service, ScopeNode provider)
        {
            if (HiddenNeeds(service.Type).IsEmpty || graph.OwnsHiddenNeeds(service.Type))
            {
                return [];
            }
            return [new(ScopePlanIssueKind.MisplacedHiddenNeeds, service, [provider])];
        }

        /// <summary>No code of the app builds a seed or a fixed value, so nothing can have its hidden needs.</summary>
        private ImmutableArray<ScopePlanIssue> HiddenNeedsOfASuppliedValue(ScopeNode value)
        {
            if (HiddenNeeds(value.Type).IsEmpty || graph.OwnsHiddenNeeds(value.Type))
            {
                return [];
            }
            return [new(ScopePlanIssueKind.MisplacedHiddenNeeds, value, Related: [])];
        }

        private Creation CreationOf(Type implementation, ConstructorChoice constructor)
        {
            ImmutableArray<ScopeNode> inputs = [.. constructor.Inputs, .. HiddenNeeds(implementation)];
            if (constructor.Problem is not { } problem)
            {
                return new(inputs, Problems: []);
            }
            var issue = new ScopePlanIssue(problem, ScopeNode.Unkeyed(implementation), Related: []);
            return new(inputs, [issue]);
        }

        private ImmutableArray<ScopeNode> HiddenNeeds(Type service)
        {
            return graph.Values.HiddenNeedsOf(service);
        }
    }

    private bool CanResolve(ScopeNode node)
    {
        if (Values.Find(node) is not null)
        {
            return true;
        }
        if (ContainerServices.KindOf(node) is not null)
        {
            return true;
        }
        if (TryGetCollectionElement(node: node, element: out _))
        {
            return true;
        }
        if (_index.Find(node).Source == ServiceSource.Missing)
        {
            return false;
        }
        return true;
    }

    private static bool TryGetCollectionElement(ScopeNode node, out ScopeNode element)
    {
        var type = node.Type;
        bool isCollection = type.IsConstructedGenericType
            && type.GetGenericTypeDefinition() == typeof(IEnumerable<>);
        if (!isCollection)
        {
            element = default;
            return false;
        }
        element = new(type.GenericTypeArguments[0], node.Key);
        return true;
    }
}
