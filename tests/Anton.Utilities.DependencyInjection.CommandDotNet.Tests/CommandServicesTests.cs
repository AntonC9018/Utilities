using Anton.Utilities.DependencyInjection.ScopePlans;
using CommandDotNet;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Anton.Utilities.DependencyInjection.CommandDotNet.Tests;

public sealed class CommandServicesTests
{
    private readonly EventLog _log = new();
    private int _builds;

    private ServiceCollection CreateServices(bool teardownFails = false)
    {
        var services = new ServiceCollection();
        services.AddScopePlans();
        services.AddSingleton(_log);
        services.AddSingleton(new TeardownMode(teardownFails));
        services.AddSingleton<RunCounter>();
        services.AddScoped<RunService>();
        services.AddSeed<Source>();
        services.AddInitialized<Schedule, ScheduleLoader>();
        services.AddArguments<SourceArguments, Source>(a => new Source(a.Dir));
        services.AddCommand<QueryCommands>();
        services.AddCommand<GuardedCommands>();
        return services;
    }

    private async Task<int> RunAsync(IServiceCollection services, params string[] args)
    {
        var settings = new AppSettings();
        settings.Commands.InheritCommandsFromBaseClasses = true;
        var runner = new AppRunner<App>(settings);
        await using var commands = runner.UseServices(services, CountingBuild);
        return await runner.RunAsync(args);
    }

    private ServiceProvider CountingBuild(IServiceCollection services)
    {
        Interlocked.Increment(ref _builds);
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Theory]
    [InlineData("Run", "given")]
    [InlineData("Nested", "given")]
    [InlineData("ByHand", "by hand")]
    public async Task SharedArgumentsBecomeASeedUnlessOneIsPassedByHand(string method, string expected)
    {
        int exitCode = await RunAsync(CreateServices(), "query", method, "--Dir", "given");

        Assert.Equal(expected: 0, actual: exitCode);
        Assert.Equal(expected: [expected, "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task ArgumentsLeftAtTheirDefaultsAreConvertedToo()
    {
        await RunAsync(CreateServices(), "query", "Run");

        Assert.Equal(expected: ["default", "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task CommandWithoutTheArgumentsMustPassTheSeed()
    {
        await Assert.ThrowsAsync<MissingSeedsException>(() => RunAsync(CreateServices(), "query", "WithoutArguments"));
    }

    [Fact]
    public async Task CommandHandlesWhatAConverterThrows()
    {
        var services = CreateServices();
        services.AddArguments<SourceArguments, Source>(_ => throw new ConversionFailedException());

        await RunAsync(services, "query", "ReportBadArguments");

        Assert.Equal(expected: ["reported", "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task ArgumentsThatTheOpenedHandlerDoesNotNeedAreNotConverted()
    {
        var services = CreateServices();
        services.AddArguments<SourceArguments, Source>(_ => throw new ConversionFailedException());

        await RunAsync(services, "query", "OpenUnrelated");

        Assert.Equal(expected: ["opened", "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task InheritedCommandMethodRuns()
    {
        await RunAsync(CreateServices(), "query", "Inherited");

        Assert.Equal(expected: ["inherited", "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task InterceptorGetsItsServicesAroundAnUnregisteredCommand()
    {
        int exitCode = await RunAsync(CreateServices(), "guarded", "--Dir", "given", "plain", "Run");

        Assert.Equal(expected: 3, actual: exitCode);
        Assert.Equal(expected: ["before given", "after", "ended"], actual: _log.Events);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("query", "Run", "--help")]
    [InlineData("query", "Run", "--unknown")]
    [InlineData("plain", "Run")]
    public async Task ContainerIsBuiltOnlyForRegisteredCommands(params string[] args)
    {
        await RunAsync(CreateServices(), args);

        Assert.Equal(expected: 0, actual: _builds);
    }

    [Theory]
    [InlineData("forgotten", "Run")]
    [InlineData("guarded", "--Dir", "given", "forgotten", "Run")]
    [InlineData("guarded", "--Dir", "given", "plain", "TakeService")]
    public async Task CommandThatWasNotAddedIsNamedAsTheProblem(params string[] args)
    {
        await Assert.ThrowsAsync<CommandNotAddedException>(() => RunAsync(CreateServices(), args));
        Assert.Empty(_log.Events);
    }

    [Fact]
    public async Task RunsShareTheContainerAndNotTheScope()
    {
        var runner = new AppRunner<App>();
        await using var commands = runner.UseServices(CreateServices(), CountingBuild);

        await runner.RunAsync("query", "ShowService");
        await runner.RunAsync("query", "ShowService");

        Assert.Equal(expected: 1, actual: _builds);
        Assert.Equal(expected: ["service 1", "ended", "service 2", "ended"], actual: _log.Events);
    }

    [Fact]
    public async Task CommandFailureEndsTheScopeAndIsReportedAsItself()
    {
        await Assert.ThrowsAsync<CommandFailedException>(() => RunAsync(CreateServices(), "query", "Fail"));

        Assert.Equal(expected: ["ended"], actual: _log.Events);
    }

    [Fact]
    public async Task CommandAndTeardownFailuresAreReportedTogether()
    {
        var services = CreateServices(teardownFails: true);

        var both = await Assert.ThrowsAsync<CleanupAfterFailureException>(() => RunAsync(services, "query", "Fail"));

        Assert.IsType<CommandFailedException>(CleanupAfterFailureException.FailureOf(both));
        var teardown = Assert.Single(both.CleanupExceptions);
        Assert.IsType<ScopeCleanupException>(teardown);
    }

    [Fact]
    public async Task TeardownFailureAfterASuccessfulCommandFailsTheRun()
    {
        var services = CreateServices(teardownFails: true);

        await Assert.ThrowsAsync<ScopeCleanupException>(() => RunAsync(services, "query", "Exit", "0"));
    }

    [Fact]
    public async Task RunAfterDisposalIsRejected()
    {
        var runner = new AppRunner<App>();
        var commands = runner.UseServices(CreateServices());
        await runner.RunAsync("query", "Exit", "0");
        await commands.DisposeAsync();
        await commands.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => runner.RunAsync("query", "Exit", "0"));
    }

    [Fact]
    public void PlanErrorsCoverWhatCommandsTake()
    {
        var services = CreateServices();
        services.AddCommand<QueryCommands>();
        Assert.Empty(services.FindPlanErrors());

        services.RemoveAll<RunService>();
        services.RemoveScopeValue<Source>();

        var missing = services.FindPlanErrors()
            .Select(e => e.Related[0].Type);
        Assert.Equal(expected: [typeof(RunService), typeof(RunService), typeof(Source)], actual: missing);
    }

    [Fact]
    public void CommandThatTakesAScopeValueIsAPlanError()
    {
        var services = CreateServices();
        services.AddCommand<TakesSchedule>();

        var errors = services.FindPlanErrors();

        Assert.All(errors, e => Assert.Equal(expected: ScopePlanIssueKind.OutsidePlannedScope, actual: e.Kind));
        var values = errors.Select(e => e.Related[0].Type);
        Assert.Equal(expected: [typeof(Source), typeof(Schedule)], actual: values);

        services.ReplaceScopeValue(new Schedule("fixed"));
        Assert.Empty(services.FindPlanErrors());
    }

    [Fact]
    public void ScopePlansMustBeAdded()
    {
        var runner = new AppRunner<App>();

        Assert.Throws<ScopePlansNotAddedException>(() => runner.UseServices(new ServiceCollection()));
    }

    [Fact]
    public void SeedOfAConverterMustBeRegistered()
    {
        var runner = new AppRunner<App>();
        var services = CreateServices();
        services.RemoveScopeValue<Source>();

        Assert.Throws<ArgumentSeedNotRegisteredException>(() => runner.UseServices(services));

        services.AddKeyedSeed<Source>("key");
        services.AddScoped(static _ => new Source("a service"));
        Assert.Throws<ArgumentSeedNotRegisteredException>(() => runner.UseServices(services));
    }

    [Fact]
    public async Task SeedOfAConverterMayBeReplacedByAFixedValue()
    {
        var runner = new AppRunner<App>();
        var services = CreateServices();
        services.ReplaceScopeValue(new Source("fixed"));

        await using var commands = runner.UseServices(services);
    }

    [Fact]
    public void CommandsThatCannotBeSuppliedAreRejectedWhenAdded()
    {
        var services = new ServiceCollection();

        Assert.Throws<CommandConstructorCountException>(() => services.AddCommand<TwoConstructors>());
        Assert.Throws<UnsupportedCommandParameterException>(() => services.AddCommand<TakesKeyed>());
        Assert.Throws<UnsupportedCommandParameterException>(() => services.AddCommand<TakesNumber>());
        Assert.Throws<UnsupportedCommandParameterException>(() => services.AddCommand<TakesReference>());
        Assert.Empty(services);
    }

    private sealed class TwoConstructors
    {
        public TwoConstructors()
        {
        }

        public TwoConstructors(EventLog log)
        {
            _ = log;
        }
    }

    private sealed class TakesSchedule(Schedule schedule)
    {
        public Schedule Schedule => schedule;
    }

    private sealed class TakesKeyed
    {
        public TakesKeyed([FromKeyedServices("key")] EventLog log)
        {
            _ = log;
        }
    }

    private sealed class TakesReference
    {
        public TakesReference(in EventLog log)
        {
            _ = log;
        }
    }

    private sealed class TakesNumber
    {
        public TakesNumber(int number)
        {
            _ = number;
        }
    }
}
