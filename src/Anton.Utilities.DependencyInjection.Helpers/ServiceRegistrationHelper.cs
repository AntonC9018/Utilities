using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.Helpers;

public static class ServiceRegistrationHelper
{
    /// <summary>
    /// Registers the class as every closed form of <paramref name="unboundServiceType"/> it
    /// implements; several forms share one instance, through a <see cref="ForwardingDescriptor"/> each,
    /// unless they are transient.
    /// </summary>
    /// <param name="unboundServiceType">An open generic type, such as <c>typeof(IHandler&lt;&gt;)</c>.</param>
    /// <returns>Whether it implements any.</returns>
    public static bool RegisterImplementationsOfGenericService<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    TImplementation>(
        this IServiceCollection services,
        Type unboundServiceType,
        ServiceLifetime lifetime)
        where TImplementation : notnull
    {
        ArgumentNullException.ThrowIfNull(unboundServiceType);
        if (!unboundServiceType.IsGenericTypeDefinition)
        {
            throw new ServiceNotOpenGenericException(unboundServiceType);
        }
        var implementationType = typeof(TImplementation);
        using var implementedServices = implementationType
            .GetImplementationsOfGenericType(unboundServiceType)
            .GetEnumerator();

        if (!implementedServices.MoveNext())
        {
            return false;
        }

        var firstImpl = implementedServices.Current;

        if (!implementedServices.MoveNext())
        {
            var descriptor = new ServiceDescriptor(
                serviceType: firstImpl,
                implementationType: implementationType,
                lifetime: lifetime);
            services.Add(descriptor);
            return true;
        }

        // Every service forwards to the class's own registration, so one instance serves them all.
        {
            var descriptor = new ServiceDescriptor(
                serviceType: implementationType,
                implementationType: implementationType,
                lifetime: lifetime);
            services.Add(descriptor);
        }

        void AddImpl(Type implementedInterface)
        {
            var descriptor = new ForwardingDescriptor(
                service: implementedInterface,
                target: implementationType,
                lifetime: lifetime);
            services.Add(descriptor);
        }

        AddImpl(firstImpl);
        do
        {
            AddImpl(implementedServices.Current);
        } while (implementedServices.MoveNext());

        return true;
    }

    /// <summary>
    /// Like <see cref="RegisterImplementationsOfGenericService"/>, but throws when the class implements no
    /// form of the service.
    /// </summary>
    /// <param name="markerServiceType">
    /// The non-generic interface that led to the class, which only classes implementing
    /// <paramref name="unboundServiceType"/> should have; named in the exception.
    /// </param>
    public static IServiceCollection RegisterRequiredImplementationsOfGenericService<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    T>(
        this IServiceCollection services,
        Type markerServiceType,
        Type unboundServiceType,
        ServiceLifetime lifetime)
        where T : notnull
    {
        bool registered = services.RegisterImplementationsOfGenericService<T>(
            unboundServiceType: unboundServiceType,
            lifetime: lifetime);
        if (!registered)
        {
            throw new InvalidMarkerServiceInheritanceException(
                markerServiceType: markerServiceType,
                unboundServiceType: unboundServiceType);
        }
        return services;
    }

    public static ImplContext<TImpl> Register<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    TImpl>(
        this IServiceCollection services,
        ServiceLifetime lifetime,
        Func<IServiceProvider, TImpl>? factory = null)
        where TImpl : class
    {
        ServiceDescriptor d;
        if (factory is null)
        {
            d = new(
                serviceType: typeof(TImpl),
                implementationType: typeof(TImpl),
                lifetime);
        }
        else
        {
            d = new(
                typeof(TImpl),
                factory,
                lifetime);
        }
        services.Add(d);
        var builder = new ImplContext<TImpl>(services, lifetime);
        return builder;
    }

    /// <summary>
    /// Registers <typeparamref name="TService"/> as the same instance, through a
    /// <see cref="ForwardingDescriptor"/>. A transient class gets a new instance each time.
    /// </summary>
    public static ImplContext<TImpl> AsService<TImpl, TService>(
        this ImplContext<TImpl> builder,
        ServiceType<TService> service = default)
        where TImpl : class, TService
    {
        _ = service;
        var descriptor = new ForwardingDescriptor(
            service: typeof(TService),
            target: typeof(TImpl),
            lifetime: builder._lifetime);
        builder._services.Add(descriptor);
        return builder;
    }
}

public readonly record struct ServiceType<T>();

public static class ServiceType
{
    public static ServiceType<T> Create<T>() => new();
}

public sealed class ImplContext<TImpl>
    where TImpl : class
{
    internal readonly IServiceCollection _services;
    internal readonly ServiceLifetime _lifetime;

    internal ImplContext(IServiceCollection services, ServiceLifetime lifetime)
    {
        _services = services;
        _lifetime = lifetime;
    }
}
