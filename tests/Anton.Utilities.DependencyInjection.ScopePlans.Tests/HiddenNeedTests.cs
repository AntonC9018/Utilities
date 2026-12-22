using Anton.Utilities.DependencyInjection.Helpers;
using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.DependencyInjection.ScopePlans.Tests.ScopePlanFixture;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

public sealed class HiddenNeedTests
{
    public static TheoryData<Action<IServiceCollection>> RegistrationsOfTheLocator()
    {
        return new()
        {
            static s => s.AddScoped<ILocator, Locator>(),
            static s => s.Register<Locator>(ServiceLifetime.Scoped)
                .AsService(ServiceType.Create<ILocator>()),
        };
    }

    [Theory]
    [MemberData(nameof(RegistrationsOfTheLocator))]
    public async Task HiddenNeedsOfAServiceInsteadOfItsImplementationAreAnError(Action<IServiceCollection> register)
    {
        var services = CreateServices();
        register(services);
        services.AddHiddenNeeds<ILocator, LessonQuery>();
        services.AddRootPlan<Consumer>();
        await using var root = services.Build();

        var error = Assert.Single(services.FindPlanErrors());
        await Assert.ThrowsAsync<ScopePlanErrorsException>(Open);

        Assert.Equal(expected: ScopePlanIssueKind.MisplacedHiddenNeeds, actual: error.Kind);
        Assert.Equal(
            expected: "AddHiddenNeeds names ILocator, which Locator provides; name Locator instead",
            actual: error.ToString());

        async Task Open()
        {
            await root.OpenScopeAsync<Consumer>(SupplySource, CancellationToken.None);
        }
    }

    [Fact]
    public void HiddenNeedsOfAScopeValueInsteadOfItsInitializerAreAnError()
    {
        var services = CreateServices();
        services.AddHiddenNeeds<LegacyReport, LessonQuery>();
        services.AddRootPlan<LegacyReportChild>();

        var error = Assert.Single(services.FindPlanErrors());

        var provider = Assert.Single(error.Related);
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(LegacyReportInitializer)), actual: provider);
    }

    [Fact]
    public void HiddenNeedsOfTheImplementationArePlannedThroughItsService()
    {
        var services = CreateServices();
        services.AddScoped<ILocator, Locator>();
        services.AddHiddenNeeds<Locator, LessonQuery>();
        using var root = services.Build();

        var plan = root.PlanOf<Consumer>();

        Assert.Empty(plan.Errors);
        Assert.Equal(expected: [typeof(LoadedSchedule)], actual: plan.Steps.Select(s => s.Value));
    }

    /// <summary>One registration of the service is a lambda, whose hidden needs do belong to the service.</summary>
    [Fact]
    public void HiddenNeedsOfAServiceWithALambdaAmongItsRegistrationsAreAccepted()
    {
        var services = CreateServices();
        services.AddScoped<ILocator>(static sp => new Locator(sp));
        services.AddScoped<ILocator, Locator>();
        services.AddHiddenNeeds<ILocator, LessonQuery>();
        using var root = services.Build();

        Assert.Empty(root.PlanOf<Consumer>().Errors);
    }

    [Fact]
    public void HiddenNeedsOfAClosedImplementationWithAnOpenRegistrationArePlanned()
    {
        var services = CreateServices();
        services.AddScoped(typeof(OpenLocator<>));
        services.AddHiddenNeeds<OpenLocator<int>, LessonQuery>();
        using var root = services.Build();

        var plan = root.PlanOf<OpenLocator<int>>();

        Assert.Empty(plan.Errors);
        Assert.Equal(expected: [typeof(LoadedSchedule)], actual: plan.Steps.Select(s => s.Value));
    }

    [Fact]
    public void HiddenNeedsOfASeedAreAnError()
    {
        var services = CreateServices();
        services.AddHiddenNeeds<SourceArgs, LessonQuery>();
        services.AddRootPlan<QueryLessonsHandler>();

        var error = Assert.Single(services.FindPlanErrors());

        Assert.Equal(
            expected: "AddHiddenNeeds names SourceArgs, which is supplied from outside, so it needs nothing",
            actual: error.ToString());
    }

    public static TheoryData<Action<IServiceCollection>> OtherRegistrationsOfTheLocator()
    {
        return new()
        {
            static s => s.AddSeed<ILocator>(),
            static s => s.AddSingleton<ILocator>(new Locator(null!)),
        };
    }

    /// <summary>What the implementation overrides does not make the service the right one to name.</summary>
    [Theory]
    [MemberData(nameof(OtherRegistrationsOfTheLocator))]
    public void HiddenNeedsOfAServiceAreAnErrorWhateverItsImplementationOverrides(Action<IServiceCollection> register)
    {
        var services = CreateServices();
        register(services);
        services.AddScoped<ILocator, Locator>();
        services.AddHiddenNeeds<ILocator, LessonQuery>();
        services.AddRootPlan<Consumer>();

        var error = Assert.Single(services.FindPlanErrors());

        Assert.Equal(expected: ScopePlanIssueKind.MisplacedHiddenNeeds, actual: error.Kind);
    }

    private sealed class OpenLocator<T>(IServiceProvider services)
    {
        public IServiceProvider Services => services;
    }

    private interface ILocator;

    private sealed class Locator(IServiceProvider services) : ILocator
    {
        public IServiceProvider Services => services;
    }

    private sealed class Consumer(ILocator locator)
    {
        public ILocator Locator => locator;
    }
}
