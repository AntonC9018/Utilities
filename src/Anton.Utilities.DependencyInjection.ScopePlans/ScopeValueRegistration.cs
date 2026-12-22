using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

internal enum ScopeValueKind
{
    Seed,
    Derived,
    Initialized,

    /// <summary>A seed replaced by a fixed value, which wins over a supplied one.</summary>
    FixedSeed,
}

/// <summary>
/// Scope-plan metadata of one seed, derived or initialized value, kept in the service collection
/// as a singleton instance next to the registrations it owns.
/// </summary>
/// <param name="FactoryOrInitializer">What builds a derived or initialized value; null for a seed or a fixed value.</param>
/// <param name="Initialize">Runs the initializer of an initialized value; null for the other kinds.</param>
/// <param name="SlotType">The slot a seed or initialized value is filled into; null for a derived or fixed value.</param>
/// <param name="OwnedDescriptors">The service registrations this value added, removed with it.</param>
internal sealed record ScopeValueRegistration(
    ScopeNode Node,
    ScopeValueKind Kind,
    Type? FactoryOrInitializer,
    Func<IServiceProvider, CancellationToken, ValueTask<object>>? Initialize,
    Type? SlotType,
    ImmutableArray<ServiceDescriptor> OwnedDescriptors);

/// <summary>What an opaque service, factory or initializer resolves at run time.</summary>
/// <param name="Service">The implementation type, or the service type of a lambda registration.</param>
internal sealed record HiddenNeed(Type Service, ScopeNode Need);

internal sealed class ScopeValueCatalog
{
    private readonly Dictionary<ScopeNode, ScopeValueRegistration> _values = [];
    private readonly Dictionary<Type, List<ScopeNode>> _hiddenNeeds = [];

    public ScopeValueCatalog(IEnumerable<ScopeValueRegistration> values, IEnumerable<HiddenNeed> hiddenNeeds)
    {
        foreach (var value in values)
        {
            if (!_values.TryAdd(value.Node, value))
            {
                throw new DuplicateScopeValueException(value.Node);
            }
        }
        foreach (var hiddenNeed in hiddenNeeds)
        {
            if (!_hiddenNeeds.TryGetValue(hiddenNeed.Service, out var needs))
            {
                needs = [];
                _hiddenNeeds[hiddenNeed.Service] = needs;
            }
            needs.Add(hiddenNeed.Need);
        }
    }

    public ScopeValueRegistration? Find(ScopeNode node)
    {
        return _values.GetValueOrDefault(node);
    }

    public bool IsSeed(ScopeNode node)
    {
        return Find(node)?.Kind == ScopeValueKind.Seed;
    }

    public bool IsFixedSeed(ScopeNode node)
    {
        return Find(node)?.Kind == ScopeValueKind.FixedSeed;
    }

    public Type SlotTypeOf(ScopeNode node)
    {
        return Find(node)?.SlotType ?? throw new MissingScopeValuePartException(node, "slot");
    }

    public ValueTask<object> InitializeAsync(
        ScopeNode node,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var initialize = Find(node)?.Initialize ?? throw new MissingScopeValuePartException(node, "initializer");
        return initialize(services, cancellationToken);
    }

    public Type InitializerOf(ScopeNode node)
    {
        var value = Find(node);
        if (value is { Kind: ScopeValueKind.Initialized, FactoryOrInitializer: { } initializer })
        {
            return initializer;
        }
        throw new MissingScopeValuePartException(node, "initializer");
    }

    public ImmutableArray<ScopeNode> HiddenNeedsOf(Type service)
    {
        if (_hiddenNeeds.TryGetValue(service, out var needs))
        {
            return [.. needs];
        }
        return [];
    }
}
