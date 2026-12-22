using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.Helpers.Tests;

public sealed class ServiceRegistrationHelperTests
{
    [Fact]
    public void EveryGenericServiceOfAClassGetsTheSameInstance()
    {
        var services = new ServiceCollection();

        bool registered = services.RegisterImplementationsOfGenericService<TextAndNumberReader>(
            unboundServiceType: typeof(IReader<>),
            lifetime: ServiceLifetime.Scoped);

        Assert.True(registered);
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<TextAndNumberReader>();
        Assert.Same(expected: reader, actual: scope.ServiceProvider.GetRequiredService<IReader<string>>());
        Assert.Same(expected: reader, actual: scope.ServiceProvider.GetRequiredService<IReader<int>>());
    }

    [Fact]
    public void ClassWithoutTheGenericServiceIsNotRegistered()
    {
        var services = new ServiceCollection();

        bool registered = services.RegisterImplementationsOfGenericService<Unrelated>(
            unboundServiceType: typeof(IReader<>),
            lifetime: ServiceLifetime.Scoped);

        Assert.False(registered);
        Assert.Empty(services);
    }

    [Fact]
    public void AsServiceSharesTheInstance()
    {
        var services = new ServiceCollection();
        services.Register<TextAndNumberReader>(ServiceLifetime.Singleton)
            .AsService(ServiceType.Create<IReader<string>>());
        using var provider = services.BuildServiceProvider();

        var reader = provider.GetRequiredService<TextAndNumberReader>();

        Assert.Same(expected: reader, actual: provider.GetRequiredService<IReader<string>>());
    }

    [Fact]
    public void GenericServiceMustBeOpen()
    {
        var services = new ServiceCollection();

        Assert.Throws<ServiceNotOpenGenericException>(Register);

        void Register()
        {
            services.RegisterImplementationsOfGenericService<TextAndNumberReader>(
                unboundServiceType: typeof(IReader<string>),
                lifetime: ServiceLifetime.Scoped);
        }
    }

    /// <summary>Forwarding would make the container dispose each instance twice, and share nothing.</summary>
    [Fact]
    public void TransientClassIsNotForwarded()
    {
        var services = new ServiceCollection();

        services.RegisterImplementationsOfGenericService<TextAndNumberReader>(
            unboundServiceType: typeof(IReader<>),
            lifetime: ServiceLifetime.Transient);

        Assert.Equal(expected: 2, actual: services.Count);
        Assert.All(services, d => Assert.Equal(expected: typeof(TextAndNumberReader), actual: d.ImplementationType));
    }

    private interface IReader<T>;

    private sealed class TextAndNumberReader : IReader<string>, IReader<int>;

    private sealed class Unrelated;
}
