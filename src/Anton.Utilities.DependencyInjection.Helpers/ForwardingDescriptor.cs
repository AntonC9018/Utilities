using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.Helpers;

/// <summary>
/// Registers a service that resolves another one, <see cref="Target"/>. Unlike with an ordinary
/// lambda, tools that inspect the service collection can see where it leads.
/// </summary>
/// <remarks>
/// With a transient lifetime every resolution makes a new instance, so nothing is shared.
/// The container disposes what each registration returned, so it disposes the instance once for the
/// target, and once more for every service it was resolved as. Make <see cref="IDisposable.Dispose"/> safe to repeat.
/// </remarks>
public sealed class ForwardingDescriptor : ServiceDescriptor
{
    /// <param name="service">The service to register.</param>
    /// <param name="target">A different type, assignable to <paramref name="service"/> and registered separately.</param>
    /// <param name="lifetime">Should be the lifetime of <paramref name="target"/>.</param>
    public ForwardingDescriptor(Type service, Type target, ServiceLifetime lifetime)
        : base(service, sp => sp.GetRequiredService(target), lifetime)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (service == target || !service.IsAssignableFrom(target))
        {
            throw new InvalidForwardingException(service: service, target: target);
        }
        Target = target;
    }

    public Type Target { get; }
}
