using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.DependencyInjection.ScopePlans.Tests.ScopePlanFixture;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

/// <summary>What stops a scope while it opens.</summary>
public sealed class OpeningTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task NullSeedIsNamed()
    {
        await using var root = CreateServices().Build();

        var exception = await Assert.ThrowsAsync<NullSeedException>(
            async () => await root.OpenScopeAsync<QueryLessonsHandler>(SupplyNull, None));

        Assert.Equal(expected: "The value supplied for the seed SourceArgs is null", actual: exception.Message);

        static void SupplyNull(ScopeInputs inputs)
        {
            inputs.Add<SourceArgs>(null!);
        }
    }

    [Fact]
    public async Task NullFromAnInitializerNamesIt()
    {
        var services = CreateServices();
        services.RemoveScopeValue<LoadedSchedule>();
        services.AddInitialized<LoadedSchedule, NullScheduleInitializer>();
        await using var root = services.Build();

        var exception = await Assert.ThrowsAsync<NullScopeValueException>(
            async () => await root.OpenScopeAsync<QueryLessonsHandler>(SupplySource, None));

        Assert.Equal(expected: "NullScheduleInitializer returned null for LoadedSchedule", actual: exception.Message);
    }

    [Fact]
    public async Task NullFromAFactoryNamesIt()
    {
        var services = CreateServices();
        services.RemoveScopeValue<TeacherSettings>();
        services.AddDerived<TeacherSettings, NullTeacherSettingsFactory>();
        await using var root = services.Build();

        var exception = await Assert.ThrowsAsync<NullScopeValueException>(
            async () => await root.OpenScopeAsync<ShowSettingsHandler>(SupplySource, None));

        Assert.Equal(expected: typeof(NullTeacherSettingsFactory), actual: exception.Producer);
    }

    [Fact]
    public async Task CancellationStopsTheNextInitializerAndClosesTheResources()
    {
        var services = CreateServices();
        services.AddSingleton<CancellationTokenSource>();
        services.AddInitialized<Cancelled, CancellingInitializer>();
        await using var root = services.Build();
        var cancellation = root.GetRequiredService<CancellationTokenSource>();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await root.OpenScopeAsync<LoadsAfterCancellation>(SupplySource, cancellation.Token));

        var log = root.GetRequiredService<LoadLog>();
        Assert.Equal(expected: ["registry opened", "registry closed"], actual: log.Order);
    }

    [Fact]
    public async Task CancellationStopsTheHandlerBeingCreated()
    {
        var services = CreateServices();
        services.AddSingleton<CancellationTokenSource>();
        services.AddInitialized<Cancelled, CancellingInitializer>();
        services.AddScoped<LoggingHandler>();
        await using var root = services.Build();
        var cancellation = root.GetRequiredService<CancellationTokenSource>();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await root.OpenScopeAsync<LoggingHandler>(SupplySource, cancellation.Token));

        Assert.Empty(root.GetRequiredService<LoadLog>().Order);
    }

    private sealed class NullScheduleInitializer : IInitializer<LoadedSchedule>
    {
        public ValueTask<LoadedSchedule> InitializeAsync(CancellationToken cancellationToken)
        {
            return new((LoadedSchedule) null!);
        }
    }

    private sealed class NullTeacherSettingsFactory : IFactory<TeacherSettings>
    {
        public TeacherSettings Create()
        {
            return null!;
        }
    }

    private sealed record Cancelled;

    /// <summary>Is cancelled while it runs, and finishes anyway.</summary>
    private sealed class CancellingInitializer(CancellationTokenSource cancellation) : IInitializer<Cancelled>
    {
        public async ValueTask<Cancelled> InitializeAsync(CancellationToken cancellationToken)
        {
            await cancellation.CancelAsync();
            return new Cancelled();
        }
    }

    private sealed class LoadsAfterCancellation(RegistrySession session, Cancelled cancelled, LoadedSchedule schedule)
    {
        public RegistrySession Session => session;
        public Cancelled Cancelled => cancelled;
        public LoadedSchedule Schedule => schedule;
    }

    private sealed class LoggingHandler
    {
        public LoggingHandler(Cancelled cancelled, LoadLog log)
        {
            _ = cancelled;
            log.Record("handler created");
        }
    }
    /// <summary>Otherwise the handler would be created without the registration, as if there were none.</summary>
    [Fact]
    public async Task NullFromTheRegistrationOfTheHandlerIsAnError()
    {
        var services = CreateServices();
        services.AddScoped<CreatableHandler>(static _ => null!);
        await using var root = services.Build();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await root.OpenScopeAsync<CreatableHandler>(None));
    }

    [Fact]
    public async Task OneClassCanInitializeSeveralValues()
    {
        var services = CreateServices();
        services.AddInitialized<Text, TextAndNumberInitializer>();
        services.AddInitialized<Number, TextAndNumberInitializer>();
        await using var root = services.Build();

        await using var scope = await root.OpenScopeAsync<NeedsTextAndNumber>(None);

        Assert.Equal(expected: "text", actual: scope.Handler.Text.Value);
        Assert.Equal(expected: 5, actual: scope.Handler.Number.Value);
    }

    private sealed class CreatableHandler;

    private sealed record Text(string Value);

    private sealed record Number(int Value);

    private sealed class TextAndNumberInitializer : IInitializer<Text>, IInitializer<Number>
    {
        ValueTask<Text> IInitializer<Text>.InitializeAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(new Text("text"));
        }

        ValueTask<Number> IInitializer<Number>.InitializeAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(new Number(5));
        }
    }

    private sealed class NeedsTextAndNumber(Text text, Number number)
    {
        public Text Text => text;
        public Number Number => number;
    }
}
