using Microsoft.Extensions.DependencyInjection;
using static Anton.Utilities.DependencyInjection.ScopePlans.Tests.ScopePlanFixture;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

public sealed class LazySeedTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private int _created;

    private SourceArgs Create()
    {
        _created++;
        return Source;
    }

    private void SupplyLazily(ScopeInputs inputs)
    {
        inputs.AddLazy(Create);
    }

    private async Task<int> CountCreated<THandler>(IServiceCollection services)
        where THandler : class
    {
        await using var root = services.Build();
        await using (await root.OpenScopeAsync<THandler>(SupplyLazily, None))
        {
        }
        return _created;
    }

    [Fact]
    public async Task SeedThatNothingNeedsIsNotCreated()
    {
        Assert.Equal(expected: 0, actual: await CountCreated<NeedsNothing>(CreateServices()));
    }

    [Fact]
    public async Task SeedThatTheHandlerNeedsIsCreated()
    {
        Assert.Equal(expected: 1, actual: await CountCreated<QueryLessonsHandler>(CreateServices()));
    }

    [Fact]
    public async Task SeedThatOnlyAForkOfAForkNeedsIsCreated()
    {
        Assert.Equal(expected: 1, actual: await CountCreated<ForksAForker>(CreateServices()));
    }

    [Fact]
    public async Task SeedIsCreatedWhenThePlanCannotTell()
    {
        Assert.Equal(expected: 1, actual: await CountCreated<HidesItsNeeds>(CreateServices()));
    }

    [Fact]
    public async Task FixedSeedIsNotCreated()
    {
        var services = CreateServices();
        services.ReplaceScopeValue(new SourceArgs("fixed"));

        Assert.Equal(expected: 0, actual: await CountCreated<QueryLessonsHandler>(services));
    }

    [Fact]
    public async Task TheLastSupplyOfASeedWins()
    {
        await using var root = CreateServices().Build();

        await using var byHand = await root.OpenScopeAsync<QueryLessonsHandler>(
            s => s.AddLazy(Create).Add(new SourceArgs("by hand")),
            None);
        Assert.Equal(expected: 0, actual: _created);
        await using var lazy = await root.OpenScopeAsync<QueryLessonsHandler>(
            s => s.Add(new SourceArgs("by hand")).AddLazy(Create),
            None);

        Assert.Equal(expected: "by hand", actual: byHand.Handler.Schedule.DataDir);
        Assert.Equal(expected: Source.DataDir, actual: lazy.Handler.Schedule.DataDir);
    }

    [Fact]
    public async Task LazySeedMustBeRegisteredEvenIfUnneeded()
    {
        await using var root = CreateServices().Build();

        await Assert.ThrowsAsync<UnregisteredSeedsException>(
            async () => await root.OpenScopeAsync<NeedsNothing>(SupplyUnregistered, None));

        static void SupplyUnregistered(ScopeInputs inputs)
        {
            inputs.AddLazy(static () => new Unregistered());
        }
    }

    private sealed class NeedsNothing;

    private sealed class ForksAForker(ScopeForkFactory<Forker> forkers)
    {
        public ScopeForkFactory<Forker> Forkers => forkers;
    }

    private sealed class Forker(ScopeForkFactory<QueryLessonsHandler> queries)
    {
        public ScopeForkFactory<QueryLessonsHandler> Queries => queries;
    }

    private sealed class HidesItsNeeds(IServiceProvider services)
    {
        public IServiceProvider Services => services;
    }
    [Fact]
    public async Task SeedIsNotCreatedWhenAnotherOneIsMissing()
    {
        var services = CreateServices();
        services.AddSeed<OtherSeed>();
        await using var root = services.Build();

        var exception = await Assert.ThrowsAsync<MissingSeedsException>(
            async () => await root.OpenScopeAsync<NeedsBothSeeds>(SupplyLazily, None));

        var missing = Assert.Single(exception.Seeds);
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(OtherSeed)), actual: missing);
        Assert.Equal(expected: 0, actual: _created);
    }

    private sealed record OtherSeed;

    private sealed class NeedsBothSeeds(SourceArgs source, OtherSeed other)
    {
        public SourceArgs Source => source;
        public OtherSeed Other => other;
    }
}
