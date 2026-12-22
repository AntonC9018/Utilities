using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>The descriptor Microsoft DI resolves for each service: the last one registered.</summary>
internal sealed class EffectiveDescriptors
{
    private readonly Dictionary<ScopeNode, ServiceDescriptor> _descriptors = [];

    public EffectiveDescriptors(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            _descriptors[new(descriptor.ServiceType, descriptor.ServiceKey)] = descriptor;
        }
    }

    /// <summary>
    /// Whether the value still provides its service. Ordinary edits of the collection may have removed
    /// or overridden its registration.
    /// </summary>
    public bool Provide(ScopeValueRegistration value)
    {
        if (!_descriptors.TryGetValue(value.Node, out var descriptor))
        {
            return false;
        }
        if (value.OwnedDescriptors.Contains(descriptor))
        {
            return true;
        }
        return false;
    }
}
