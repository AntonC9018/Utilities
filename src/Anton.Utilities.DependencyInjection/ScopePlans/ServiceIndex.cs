using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

internal enum ServiceSource
{
    Missing,

    /// <summary>Singletons cannot depend on scoped values, so the plan stops there.</summary>
    Singleton,

    Type,
    Lambda,
}

internal readonly record struct ServiceRecipe(ServiceSource Source, Type? Implementation);

/// <summary>An open generic keeps its open implementation.</summary>
/// <param name="Order">The position among all registrations.</param>
internal readonly record struct IndexedService(int Order, ServiceLifetime Lifetime, Type? Implementation)
{
    public static IndexedService Of(ServiceDescriptor descriptor, int order)
    {
        var implementation = descriptor.IsKeyedService
            ? descriptor.KeyedImplementationType
            : descriptor.ImplementationType;
        return new(order, descriptor.Lifetime, implementation);
    }
}

/// <summary>Keeps no descriptors, so it never retains objects captured by factory lambdas.</summary>
internal sealed class ServiceIndex
{
    private static readonly ServiceRecipe _missing = new(ServiceSource.Missing, Implementation: null);

    private readonly Dictionary<ScopeNode, List<IndexedService>> _services = [];
    private readonly Dictionary<ScopeNode, int> _positions = [];

    public ServiceIndex(IServiceCollection services)
    {
        foreach (var (order, descriptor) in services.Index())
        {
            var node = new ScopeNode(descriptor.ServiceType, descriptor.ServiceKey);
            _positions.TryAdd(node, _positions.Count);
            if (!_services.TryGetValue(node, out var list))
            {
                list = [];
                _services[node] = list;
            }
            list.Add(IndexedService.Of(descriptor, order));
        }
    }

    /// <summary>Registered services in registration order, without open generics.</summary>
    public IEnumerable<ScopeNode> ClosedServices()
    {
        return _positions
            .OrderBy(p => p.Value)
            .Select(p => p.Key)
            .Where(n => !n.Type.IsGenericTypeDefinition);
    }

    /// <summary>
    /// The registration Microsoft DI resolves for a single service: the last one for exactly this
    /// type, or else the last open generic. One whose constraints the type breaks counts as missing.
    /// </summary>
    public ServiceRecipe Find(ScopeNode node)
    {
        var registrations = RegistrationsOf(node);
        if (registrations.Count == 0)
        {
            registrations = OpenRegistrationsOf(node);
        }
        if (registrations.Count == 0)
        {
            return _missing;
        }
        return RecipeOf(registrations[^1], node.Type);
    }

    /// <summary>
    /// Where the node's service was first registered, relative to other services; closed generics
    /// share their open registration's position. Unregistered nodes come last.
    /// </summary>
    public int PositionOf(ScopeNode node)
    {
        if (_positions.TryGetValue(node, out var exact))
        {
            return exact;
        }
        if (!node.Type.IsConstructedGenericType)
        {
            return int.MaxValue;
        }
        var open = new ScopeNode(node.Type.GetGenericTypeDefinition(), node.Key);
        return _positions.GetValueOrDefault(open, int.MaxValue);
    }

    /// <summary>
    /// Every registration in order, open generics included, as <see cref="IEnumerable{T}"/> resolves
    /// them. Those whose constraints the type breaks are left out.
    /// </summary>
    public IEnumerable<ServiceRecipe> FindEach(ScopeNode node)
    {
        return RegistrationsOf(node)
            .Concat(OpenRegistrationsOf(node))
            .OrderBy(r => r.Order)
            .Select(r => RecipeOf(r, node.Type))
            .Where(r => r.Source != ServiceSource.Missing);
    }

    private List<IndexedService> RegistrationsOf(ScopeNode node)
    {
        return _services.GetValueOrDefault(node, []);
    }

    private List<IndexedService> OpenRegistrationsOf(ScopeNode node)
    {
        if (!node.Type.IsConstructedGenericType)
        {
            return [];
        }
        var genericDefinition = node.Type.GetGenericTypeDefinition();
        return RegistrationsOf(new(genericDefinition, node.Key));
    }

    private static ServiceRecipe RecipeOf(IndexedService registration, Type serviceType)
    {
        var implementation = registration.Implementation;
        if (implementation is { IsGenericTypeDefinition: true })
        {
            implementation = TryClose(implementation, serviceType.GenericTypeArguments);
            if (implementation is null)
            {
                return _missing;
            }
        }
        if (registration.Lifetime == ServiceLifetime.Singleton)
        {
            return new(ServiceSource.Singleton, Implementation: null);
        }
        if (implementation is null)
        {
            return new(ServiceSource.Lambda, Implementation: null);
        }
        return new(ServiceSource.Type, implementation);
    }

    /// <summary>Returns null when an argument breaks a constraint, which only trying can tell.</summary>
    private static Type? TryClose(Type openGeneric, Type[] arguments)
    {
        try
        {
            return openGeneric.MakeGenericType(arguments);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
