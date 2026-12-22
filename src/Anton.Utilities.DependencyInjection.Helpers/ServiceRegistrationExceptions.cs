namespace Anton.Utilities.DependencyInjection.Helpers;

public sealed class InvalidMarkerServiceInheritanceException(Type markerServiceType, Type unboundServiceType)
    : InvalidOperationException($"{markerServiceType.Name} should only be inherited via {unboundServiceType.Name}")
{
    public Type MarkerServiceType { get; } = markerServiceType;
    public Type UnboundServiceType { get; } = unboundServiceType;
}

public sealed class ServiceNotOpenGenericException(Type service)
    : InvalidOperationException($"{service} is not an open generic type, such as typeof(IHandler<>)")
{
    public Type Service { get; } = service;
}

public sealed class InvalidForwardingException(Type service, Type target)
    : InvalidOperationException($"{service.Name} cannot forward to {target.Name}: the target must be another type assignable to it")
{
    public Type Service { get; } = service;
    public Type Target { get; } = target;
}
