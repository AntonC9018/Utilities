using Anton.Utilities.DependencyInjection.Helpers;
using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.DependencyInjection.ScopePlans.Tests.ScopePlanFixture;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

public sealed class ForwardedServiceTests
{
    [Theory]
    [InlineData(typeof(Consumer))]
    [InlineData(typeof(CollectionConsumer))]
    public void PlanFollowsAForwardedServiceToItsTarget(Type handler)
    {
        var services = CreateServices();
        services.Register<ScheduleReader>(ServiceLifetime.Scoped)
            .AsService(ServiceType.Create<IScheduleReader>());
        using var root = services.Build();

        var plan = root.GetRequiredService<ScopePlanGraph>()
            .GetPlan(handler);

        Assert.Empty(plan.Errors);
        Assert.Empty(plan.Warnings);
        Assert.Equal(expected: [typeof(LoadedSchedule)], actual: plan.Steps.Select(s => s.Value));
    }

    [Fact]
    public void ForwardingToAnUnregisteredTargetIsAnError()
    {
        var services = CreateServices();
        services.Add(new ForwardingDescriptor(
            service: typeof(IScheduleReader),
            target: typeof(ScheduleReader),
            lifetime: ServiceLifetime.Scoped));
        using var root = services.BuildServiceProvider();

        var error = Assert.Single(root.PlanOf<Consumer>().Errors);

        Assert.Equal(expected: ScopePlanIssueKind.MissingRegistration, actual: error.Kind);
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(IScheduleReader)), actual: error.Subject);
    }

    private interface IScheduleReader;

    private sealed class ScheduleReader(LoadedSchedule schedule) : IScheduleReader
    {
        public LoadedSchedule Schedule => schedule;
    }

    private sealed class Consumer(IScheduleReader reader)
    {
        public IScheduleReader Reader => reader;
    }

    private sealed class CollectionConsumer(IEnumerable<IScheduleReader> readers)
    {
        public IEnumerable<IScheduleReader> Readers => readers;
    }
}
