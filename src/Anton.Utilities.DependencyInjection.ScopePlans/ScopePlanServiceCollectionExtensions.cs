using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

public static class ScopePlanServiceCollectionExtensions
{
    /// <summary>
    /// Repeated calls are harmless, and it may come before or after the scope values. Plans read
    /// <paramref name="services"/> itself, so what is added only to a copy of it is not planned.
    /// </summary>
    public static IServiceCollection AddScopePlans(this IServiceCollection services)
    {
        // The graph reads the collection when the container first builds it; it keeps only its index.
        services.TryAddSingleton(sp => new ScopePlanGraph(
            services,
            sp.GetServices<ScopeValueRegistration>(),
            sp.GetServices<HiddenNeed>()));
        services.TryAddSingleton(service: typeof(ScopePlan<>), implementationType: typeof(ContainerScopePlan<>));
        services.TryAddScoped(service: typeof(ScopeForkFactory<>), implementationType: typeof(ContainerScopeForkFactory<>));
        services.TryAddScoped<ScopeState>();
        services.TryAddScoped(static sp => sp.GetRequiredService<ScopeState>().Resources);
        return services;
    }

    /// <summary>
    /// The caller owns the value; the scope never disposes it.
    /// Throws when <typeparamref name="T"/> is already a scope value.
    /// </summary>
    public static IServiceCollection AddSeed<T>(this IServiceCollection services)
        where T : class
    {
        ImmutableArray<ServiceDescriptor> descriptors =
        [
            ServiceDescriptor.Scoped<Slot<T>, Slot<T>>(),
            ServiceDescriptor.Scoped(static sp => sp.GetRequiredService<Slot<T>>().Value),
        ];
        return services.AddSeed<T>(ScopeNode.Unkeyed(typeof(T)), descriptors);
    }

    /// <summary>
    /// A keyed seed. Consumers take it through <see cref="FromKeyedServicesAttribute"/>
    /// and stay unkeyed themselves. Throws when a seed with the same key is already registered,
    /// and for <see cref="KeyedService.AnyKey"/>, because each seed is supplied for one key.
    /// </summary>
    public static IServiceCollection AddKeyedSeed<T>(this IServiceCollection services, object key)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key == KeyedService.AnyKey)
        {
            throw new AnyKeySeedException(typeof(T));
        }
        ImmutableArray<ServiceDescriptor> descriptors =
        [
            ServiceDescriptor.KeyedScoped<Slot<T>, Slot<T>>(key),
            ServiceDescriptor.KeyedScoped(key, static (sp, k) => sp.GetRequiredKeyedService<Slot<T>>(k).Value),
        ];
        return services.AddSeed<T>(new ScopeNode(typeof(T), key), descriptors);
    }

    private static IServiceCollection AddSeed<T>(
        this IServiceCollection services,
        ScopeNode node,
        ImmutableArray<ServiceDescriptor> descriptors)
        where T : class
    {
        var registration = new ScopeValueRegistration(
            Node: node,
            Kind: ScopeValueKind.Seed,
            FactoryOrInitializer: null,
            Initialize: null,
            SlotType: typeof(Slot<T>),
            OwnedDescriptors: descriptors);
        return services.AddScopeValue(registration);
    }

    /// <summary>Throws when <typeparamref name="T"/> is already a scope value.</summary>
    public static IServiceCollection AddDerived<T, TFactory>(this IServiceCollection services)
        where T : class
        where TFactory : class, IFactory<T>
    {
        RejectSelfProduced(value: typeof(T), producer: typeof(TFactory));
        ImmutableArray<ServiceDescriptor> descriptors =
        [
            ServiceDescriptor.Transient<TFactory, TFactory>(),
            ServiceDescriptor.Scoped(static sp =>
            {
                var value = sp.GetRequiredService<TFactory>().Create();
                ScopeValueGuard.CheckProduced(ScopeNode.Unkeyed(typeof(T)), value, producer: typeof(TFactory));
                return value;
            }),
        ];
        var registration = new ScopeValueRegistration(
            Node: ScopeNode.Unkeyed(typeof(T)),
            Kind: ScopeValueKind.Derived,
            FactoryOrInitializer: typeof(TFactory),
            Initialize: null,
            SlotType: null,
            OwnedDescriptors: descriptors);
        return services.AddScopeValue(registration);
    }

    /// <summary>Throws when <typeparamref name="T"/> is already a scope value.</summary>
    public static IServiceCollection AddInitialized<T, TInitializer>(this IServiceCollection services)
        where T : class
        where TInitializer : class, IInitializer<T>
    {
        RejectSelfProduced(value: typeof(T), producer: typeof(TInitializer));
        ImmutableArray<ServiceDescriptor> descriptors =
        [
            ServiceDescriptor.Transient<TInitializer, TInitializer>(),
            ServiceDescriptor.Scoped<Slot<T>, Slot<T>>(),
            ServiceDescriptor.Scoped(static sp => sp.GetRequiredService<Slot<T>>().Value),
        ];
        var registration = new ScopeValueRegistration(
            Node: ScopeNode.Unkeyed(typeof(T)),
            Kind: ScopeValueKind.Initialized,
            FactoryOrInitializer: typeof(TInitializer),
            Initialize: InitializeAsync<T, TInitializer>,
            SlotType: typeof(Slot<T>),
            OwnedDescriptors: descriptors);
        return services.AddScopeValue(registration);
    }

    /// <summary>Both would be the same service, so resolving the producer would resolve the value instead.</summary>
    private static void RejectSelfProduced(Type value, Type producer)
    {
        if (value == producer)
        {
            throw new SelfProducedScopeValueException(value);
        }
    }

    private static async ValueTask<object> InitializeAsync<T, TInitializer>(
        IServiceProvider services,
        CancellationToken cancellationToken)
        where T : class
        where TInitializer : class, IInitializer<T>
    {
        var initializer = services.GetRequiredService<TInitializer>();
        return await initializer.InitializeAsync(cancellationToken);
    }

    private static IServiceCollection AddScopeValue(this IServiceCollection services, ScopeValueRegistration registration)
    {
        if (services.FindScopeValue(registration.Node) is not null)
        {
            throw new DuplicateScopeValueException(registration.Node);
        }
        if (services.FindRecord(registration.Node) is { } overridden)
        {
            services.Discard(overridden);
        }
        foreach (var descriptor in registration.OwnedDescriptors)
        {
            services.Add(descriptor);
        }
        services.AddSingleton(registration);
        return services;
    }

    /// <summary>
    /// Removes the seed, derived or initialized value <typeparamref name="T"/>, so it can be added
    /// again, possibly as another kind. Throws when it is not registered.
    /// </summary>
    public static IServiceCollection RemoveScopeValue<T>(this IServiceCollection services)
        where T : class
    {
        return services.RemoveScopeValue(ScopeNode.Unkeyed(typeof(T)));
    }

    /// <summary>Throws when the keyed scope value is not registered.</summary>
    public static IServiceCollection RemoveScopeValue<T>(this IServiceCollection services, object key)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(key);
        return services.RemoveScopeValue(new ScopeNode(typeof(T), key));
    }

    /// <summary>
    /// Removes the value's record and exactly the registrations it added, so container validation
    /// no longer requires its dependencies and an unrelated registration of the same type stays.
    /// </summary>
    private static IServiceCollection RemoveScopeValue(this IServiceCollection services, ScopeNode node)
    {
        services.TakeScopeValue(node);
        return services;
    }

    private static ScopeValueRegistration TakeScopeValue(this IServiceCollection services, ScopeNode node)
    {
        var registration = services.FindScopeValue(node) ?? throw new ScopeValueNotRegisteredException(node);
        services.Discard(registration);
        return registration;
    }

    private static void Discard(this IServiceCollection services, ScopeValueRegistration registration)
    {
        var record = services.First(d => ReferenceEquals(objA: d.ImplementationInstance, objB: registration));
        services.Remove(record);
        foreach (var owned in registration.OwnedDescriptors)
        {
            services.Remove(owned);
        }
    }

    /// <summary>
    /// Makes <paramref name="value"/> the seed, derived or initialized value <typeparamref name="T"/>
    /// of every scope, such as a fake in a test that uses the app's registrations. A replaced seed no
    /// longer has to be supplied, and wins over a supplied one. The caller owns the value. Throws when
    /// <typeparamref name="T"/> is not a scope value, or <paramref name="value"/> is disposable.
    /// </summary>
    public static IServiceCollection ReplaceScopeValue<T>(this IServiceCollection services, T value)
        where T : class
    {
        var descriptor = ServiceDescriptor.Scoped(_ => value);
        return services.ReplaceScopeValue(ScopeNode.Unkeyed(typeof(T)), value, descriptor);
    }

    /// <inheritdoc cref="ReplaceScopeValue{T}(IServiceCollection, T)"/>
    public static IServiceCollection ReplaceScopeValue<T>(this IServiceCollection services, object key, T value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(key);
        var descriptor = ServiceDescriptor.KeyedScoped(key, (_, _) => value);
        return services.ReplaceScopeValue(new ScopeNode(typeof(T), key), value, descriptor);
    }

    private static IServiceCollection ReplaceScopeValue(
        this IServiceCollection services,
        ScopeNode node,
        object value,
        ServiceDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(value);
        ScopeValueGuard.RejectDisposable(node, value);
        var replaced = services.TakeScopeValue(node);
        var kind = replaced.Kind is ScopeValueKind.Seed or ScopeValueKind.FixedSeed
            ? ScopeValueKind.FixedSeed
            : ScopeValueKind.Derived;
        var registration = new ScopeValueRegistration(
            Node: node,
            Kind: kind,
            FactoryOrInitializer: null,
            Initialize: null,
            SlotType: null,
            OwnedDescriptors: [descriptor]);
        return services.AddScopeValue(registration);
    }

    /// <summary>Null also when ordinary edits of the collection removed or overrode the value.</summary>
    private static ScopeValueRegistration? FindScopeValue(this IServiceCollection services, ScopeNode node)
    {
        if (services.FindRecord(node) is not { } registration)
        {
            return null;
        }
        if (!new EffectiveDescriptors(services).Provide(registration))
        {
            return null;
        }
        return registration;
    }

    private static ScopeValueRegistration? FindRecord(this IServiceCollection services, ScopeNode node)
    {
        return services.InstancesOf<ScopeValueRegistration>()
            .FirstOrDefault(v => v.Node == node);
    }

    /// <summary>
    /// Declares what an opaque service, factory or initializer resolves at run time,
    /// until it is converted to constructor injection. The plan warning stays.
    /// <typeparamref name="TService"/> is the implementation type, or the service type of a
    /// lambda registration. Naming the service of an implementation is a plan error.
    /// </summary>
    public static IServiceCollection AddHiddenNeeds<TService, TNeed>(this IServiceCollection services)
    {
        var need = new HiddenNeed(Service: typeof(TService), Need: ScopeNode.Unkeyed(typeof(TNeed)));
        services.AddSingleton(need);
        return services;
    }

    /// <summary>
    /// Declares a class that something other than the container creates, taking
    /// <paramref name="dependencies"/> from the root container or an invocation scope, so
    /// <see cref="FindPlanErrors"/> checks them.
    /// </summary>
    public static IServiceCollection AddExternalConsumer(
        this IServiceCollection services,
        Type consumer,
        IEnumerable<Type> dependencies)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        ImmutableArray<Type> types = [.. dependencies];
        foreach (var type in types)
        {
            ArgumentNullException.ThrowIfNull(type, nameof(dependencies));
        }
        return services.AddSingleton(new ExternalConsumer(consumer, types));
    }

    /// <summary>
    /// Makes <see cref="FindPlanErrors"/> check the plan of <typeparamref name="THandler"/>, for a
    /// handler opened with <c>OpenScopeAsync</c>, which nothing in the services shows. It registers
    /// no service, and opening works without it. Repeated calls are harmless.
    /// </summary>
    public static IServiceCollection AddRootPlan<THandler>(this IServiceCollection services)
        where THandler : class
    {
        return services.AddSingleton(new RootPlan(typeof(THandler)));
    }

    /// <summary>
    /// Finds what would stop a planned scope from opening, without creating anything; for a test that
    /// asserts it is empty. Checks the dependencies of external consumers, and the plan of every
    /// handler that is listed with <see cref="AddRootPlan"/>, or that a registered service, an
    /// external consumer or another checked handler can open forks for.
    /// </summary>
    /// <remarks>
    /// Handlers opened with <c>OpenScopeAsync</c> but not listed are not checked. Seeds that nobody
    /// supplies, and fork factories behind an opaque dependency, are not found.
    /// Whether registered services can be created, singletons included, is left to
    /// <c>ServiceProviderOptions.ValidateOnBuild</c>.
    /// </remarks>
    public static ImmutableArray<ScopePlanIssue> FindPlanErrors(this IServiceCollection services)
    {
        services.RequireScopePlans();
        var graph = new ScopePlanGraph(
            services,
            services.InstancesOf<ScopeValueRegistration>(),
            services.InstancesOf<HiddenNeed>());
        var search = new PlanErrorSearch(graph);
        return search.Find(services.InstancesOf<ExternalConsumer>(), services.InstancesOf<RootPlan>());
    }

    /// <summary>
    /// Whether <paramref name="type"/> is an unkeyed seed, possibly replaced by a fixed value. One that an
    /// ordinary registration overrides is not.
    /// </summary>
    public static bool HasSeed(this IServiceCollection services, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var value = services.FindScopeValue(ScopeNode.Unkeyed(type));
        return value is { Kind: ScopeValueKind.Seed or ScopeValueKind.FixedSeed };
    }

    /// <summary>Throws when <see cref="AddScopePlans"/> was not called.</summary>
    public static void RequireScopePlans(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(ScopePlanGraph)))
        {
            throw new ScopePlansNotAddedException();
        }
    }

    private static IEnumerable<T> InstancesOf<T>(this IServiceCollection services)
        where T : class
    {
        return services.Select(d => d.ImplementationInstance)
            .OfType<T>();
    }
}
