using Anton.Utilities.DependencyInjection.ScopePlans;
using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.DependencyInjection.ScopePlans.Tests.ScopePlanFixture;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

public sealed class RootScopeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ScopeOpenedFromTheRootFillsItsValuesAndClosesItsResources()
    {
        await using var root = CreateServices().Build();

        var scope = await root.OpenScopeAsync<GradeImportHandler>(SupplySource, None);
        var connection = scope.Handler.Session.Connection;
        await using (await scope.Handler.Copies.OpenAsync(s => s.Add(new QuizArgs(1)), None))
        {
        }
        Assert.False(connection.IsClosed);
        await scope.DisposeAsync();

        Assert.True(connection.IsClosed);
    }

    [Fact]
    public async Task FailureToOpenFromTheRootIsReportedAsItself()
    {
        await using var root = CreateServices().Build();

        await Assert.ThrowsAsync<MissingSeedsException>(
            async () => await root.OpenScopeAsync<GradeImportHandler>(None));
    }

    [Fact]
    public async Task SharedInputsReachEveryScopeAndInputsPassedByHandWin()
    {
        await using var root = CreateServices().Build();
        var runs = 0;
        await using var invocation = await InvocationScope.OpenAsync(root, Supply);
        var forks = invocation.Services.Forks<QueryForkingHandler>();

        await using var shared = await forks.OpenAsync(None);
        await using var byHand = await forks.OpenAsync(s => s.Add(new SourceArgs("by hand")), None);
        await using var grandchild = await byHand.Handler.Queries.OpenAsync(None);

        Assert.Equal(expected: "shared", actual: shared.Handler.Schedule.DataDir);
        Assert.Equal(expected: "by hand", actual: byHand.Handler.Schedule.DataDir);
        Assert.Same(expected: byHand.Handler.Schedule, actual: grandchild.Handler.Schedule);
        Assert.Equal(expected: 2, actual: runs);

        void Supply(ScopeInputs inputs)
        {
            runs++;
            inputs.Add(new SourceArgs("shared"));
        }
    }

    /// <summary>Runs forks in parallel, each reading the parent's values while siblings open.</summary>
    [Fact]
    public async Task ForksOpenedInParallelInheritTheSameValues()
    {
        await using var root = CreateServices().Build();
        await using var parent = await root.OpenScopeAsync<QueryForkingHandler>(SupplySource, None);

        var openings = Enumerable.Range(start: 0, count: 100)
            .Select(_ => Task.Run(OpenAndRead));
        var schedules = await Task.WhenAll(openings);

        Assert.All(schedules, s => Assert.Same(expected: parent.Handler.Schedule, actual: s));

        async Task<LoadedSchedule> OpenAndRead()
        {
            await using var fork = await parent.Handler.Queries.OpenAsync(None);
            return fork.Handler.Schedule;
        }
    }

    [Fact]
    public async Task FailuresAlongsideACleanupFailureAreScopePlanExceptionsWithOnePrimaryFailure()
    {
        var primary = new SupplyFailedException();
        var first = CleanupAfterFailureException.Create(primary, [new ResourceCloseFailedException()]);
        var cleanup = new CleanupFailures();
        await cleanup.Run(static () => throw new ResourceCloseFailedException());

        var both = Assert.Throws<CleanupAfterFailureException>(() => cleanup.ThrowIfAnyAlongside(first));

        Assert.IsAssignableFrom<ScopePlanException>(both);
        Assert.Same(expected: primary, actual: CleanupAfterFailureException.FailureOf(both));
        Assert.Equal(expected: 2, actual: both.CleanupExceptions.Length);
    }

    [Fact]
    public async Task ReplacedSeedWinsOverASuppliedOne()
    {
        var services = CreateServices();
        services.ReplaceScopeValue(new SourceArgs("fixed"));
        services.ReplaceScopeValue(key: "previous", value: new SourceArgs("fixed previous"));
        await using var root = services.Build();

        await using var supplied = await root.OpenScopeAsync<CompareSemestersHandler>(SupplySource, None);
        await using var notSupplied = await root.OpenScopeAsync<CompareSemestersHandler>(None);

        Assert.Equal(expected: "fixed previous->fixed", actual: supplied.Handler.Describe());
        Assert.Equal(expected: "fixed previous->fixed", actual: notSupplied.Handler.Describe());
    }

    [Fact]
    public async Task ReplacedInitializedValueIsNotLoadedAndCannotBeSupplied()
    {
        var schedule = new LoadedSchedule("fixed", Load: 7);
        var services = CreateServices();
        services.ReplaceScopeValue(new LoadedSchedule("replaced again below", Load: 0));
        services.ReplaceScopeValue(schedule);
        await using var root = services.Build();

        await using var scope = await root.OpenScopeAsync<QueryLessonsHandler>(None);

        Assert.Same(expected: schedule, actual: scope.Handler.Schedule);
        var log = root.GetRequiredService<LoadLog>();
        Assert.Empty(log.Order);
        await Assert.ThrowsAsync<UnregisteredSeedsException>(OpenSupplyingTheSchedule);

        async Task OpenSupplyingTheSchedule()
        {
            await root.OpenScopeAsync<QueryLessonsHandler>(s => s.Add(schedule), None);
        }
    }

    [Fact]
    public async Task CollectionOfAScopeValueIsLoadedLikeTheValue()
    {
        await using var root = CreateServices().Build();

        await Assert.ThrowsAsync<MissingSeedsException>(
            async () => await root.OpenScopeAsync<AllSchedules>(None));
        await using var scope = await root.OpenScopeAsync<AllSchedules>(SupplySource, None);

        Assert.Single(scope.Handler.Schedules);
    }

    private sealed class AllSchedules(IEnumerable<LoadedSchedule> schedules)
    {
        public IEnumerable<LoadedSchedule> Schedules => schedules;
    }

    [Fact]
    public void FindPlanErrorsNeedsScopePlans()
    {
        Assert.Throws<ScopePlansNotAddedException>(() => new ServiceCollection().FindPlanErrors());
    }

    [Fact]
    public void ReplacingChecksTheValueBeforeChangingAnything()
    {
        var services = CreateServices();
        using var disposable = new DisposableSource();
        int count = services.Count;

        Assert.Throws<DisposableScopeValueException>(() => services.ReplaceScopeValue<SourceBase>(disposable));
        Assert.Throws<ScopeValueNotRegisteredException>(() => services.ReplaceScopeValue(new Unregistered()));

        Assert.Equal(expected: count, actual: services.Count);
    }

    [Fact]
    public void FindPlanErrorsFollowsForksFromRegisteredServicesAndExternalConsumers()
    {
        var services = CreateServices();
        Assert.Empty(services.FindPlanErrors());

        services.AddExternalConsumer(typeof(External), [typeof(ScopeForkFactory<OuterHandler>), typeof(Unregistered)]);
        services.AddScoped<RegisteredOpener>();
        var errors = services.FindPlanErrors();

        ScopeNode[] subjects =
        [
            ScopeNode.Unkeyed(typeof(External)),
            ScopeNode.Unkeyed(typeof(DisposableValue)),
            ScopeNode.Unkeyed(typeof(BrokenHandler)),
        ];
        Assert.Equal(expected: subjects, actual: errors.Select(e => e.Subject));
    }

    [Fact]
    public void FindPlanErrorsChecksRootPlansAndWhatTheyFork()
    {
        var services = CreateServices();

        services.AddRootPlan<OuterHandler>();
        services.AddRootPlan<OuterHandler>();

        var error = Assert.Single(services.FindPlanErrors());
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(BrokenHandler)), actual: error.Subject);
    }

    [Fact]
    public async Task HandlerBuiltByALambdaIsAWarningAndStillOpens()
    {
        var services = CreateServices();
        await using var root = services.Build();

        var plan = root.PlanOf<LambdaPlanner>();
        await using var scope = await root.OpenScopeAsync<LambdaPlanner>(SupplySource, None);

        var warning = Assert.Single(plan.Warnings);
        Assert.Equal(expected: ScopePlanIssueKind.LambdaRegistration, actual: warning.Kind);
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(LambdaPlanner)), actual: warning.Subject);
        Assert.StartsWith(expectedStartString: "LambdaPlanner is built by a lambda", actualString: warning.ToString());
        Assert.NotNull(scope.Handler.Query);
    }

    private sealed class External;

    /// <summary>Not registered, and forks a handler that cannot be created.</summary>
    private sealed class OuterHandler(LessonQuery query, ScopeForkFactory<BrokenHandler> broken)
    {
        public LessonQuery Query => query;
        public ScopeForkFactory<BrokenHandler> Broken => broken;
    }

    private sealed class RegisteredOpener(ScopeForkFactory<DisposableValueHandler> forks)
    {
        public ScopeForkFactory<DisposableValueHandler> Forks => forks;
    }
    [Fact]
    public void FindPlanErrorsFollowsForksFromEveryRegistrationOfAService()
    {
        var services = CreateServices();
        services.AddScoped<IPlugin, ForkingPlugin>();
        services.AddScoped<IPlugin, SimplePlugin>();

        var error = Assert.Single(services.FindPlanErrors());

        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(BrokenWorkflow)), actual: error.Subject);
    }

    private interface IPlugin;

    private sealed class SimplePlugin : IPlugin;

    private sealed class ForkingPlugin(ScopeForkFactory<BrokenWorkflow> workflows) : IPlugin
    {
        public ScopeForkFactory<BrokenWorkflow> Workflows => workflows;
    }

    private sealed class BrokenWorkflow(INotRegistered missing)
    {
        public INotRegistered Missing => missing;
    }

    private interface INotRegistered;
    [Fact]
    public void PlanFollowsACollectionOfForkFactories()
    {
        var services = CreateServices();
        services.AddRootPlan<TakesForkFactories>();

        var error = Assert.Single(services.FindPlanErrors());

        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(BrokenWorkflow)), actual: error.Subject);
        using var root = services.Build();
        Assert.Empty(root.PlanOf<TakesForkFactories>().Warnings);
    }

    private sealed class TakesForkFactories(
        IEnumerable<ScopeForkFactory<BrokenWorkflow>> workflows,
        IEnumerable<ScopeResources> resources)
    {
        public IEnumerable<ScopeForkFactory<BrokenWorkflow>> Workflows => workflows;
        public IEnumerable<ScopeResources> Resources => resources;
    }
}
