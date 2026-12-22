using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.Helpers.Tests;

public sealed class ForwardingDescriptorTests
{
    [Fact]
    public void RegistrationHelpersNameTheTarget()
    {
        var services = new ServiceCollection();
        services.Register<Implementation>(ServiceLifetime.Scoped)
            .AsService(ServiceType.Create<IService>());

        var forwarding = Assert.IsType<ForwardingDescriptor>(services[1]);

        Assert.Equal(expected: typeof(IService), actual: forwarding.ServiceType);
        Assert.Equal(expected: typeof(Implementation), actual: forwarding.Target);
        Assert.Equal(expected: ServiceLifetime.Scoped, actual: forwarding.Lifetime);
    }

    [Theory]
    [InlineData(typeof(Implementation), typeof(Implementation))]
    [InlineData(typeof(Implementation), typeof(IService))]
    public void TargetMustBeAnotherTypeAssignableToTheService(Type service, Type target)
    {
        var exception = Assert.Throws<InvalidForwardingException>(
            () => new ForwardingDescriptor(service: service, target: target, lifetime: ServiceLifetime.Scoped));

        Assert.Equal(expected: target, actual: exception.Target);
    }

    private interface IService;

    private sealed class Implementation : IService;
}
