using Anton.Utilities.DependencyInjection.ScopePlans;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.Tests.ScopePlans;

/// <summary>The plan finds the registrations that Microsoft DI resolves for a closed generic.</summary>
public sealed class OpenGenericTests
{
    private interface IRepo<T>;

    private sealed class ValueRepo<T> : IRepo<T>
        where T : struct;

    private sealed class NeedsQuery<T>(LessonQuery query) : IRepo<T>
    {
        public LessonQuery Query => query;
    }

    private sealed class NeedsSource(SourceArgs source) : IRepo<string>
    {
        public SourceArgs Source => source;
    }

    private static ScopePlanGraph GraphOf(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddScopePlans();
        services.AddSeed<LessonQuery>();
        services.AddSeed<SourceArgs>();
        register(services);
        using var root = services.BuildServiceProvider();
        return root.GetRequiredService<ScopePlanGraph>();
    }

    [Fact]
    public void CollectionSkipsARegistrationWhoseConstraintTheTypeBreaks()
    {
        var graph = GraphOf(static s => s.AddScoped(serviceType: typeof(IRepo<>), implementationType: typeof(ValueRepo<>)));

        var all = graph.GetNode(ScopeNode.Unkeyed(typeof(IEnumerable<IRepo<string>>)));
        var single = graph.GetNode(ScopeNode.Unkeyed(typeof(IRepo<string>)));

        Assert.Empty(all.Closure.Issues);
        var issue = Assert.Single(single.Closure.Issues);
        Assert.Equal(expected: ScopePlanIssueKind.BrokenConstraint, actual: issue.Kind);
    }

    [Fact]
    public void CollectionHasExactAndOpenRegistrationsInOrder()
    {
        var graph = GraphOf(static s =>
        {
            s.AddScoped(serviceType: typeof(IRepo<>), implementationType: typeof(NeedsQuery<>));
            s.AddScoped<IRepo<string>, NeedsSource>();
        });

        var all = graph.GetNode(ScopeNode.Unkeyed(typeof(IEnumerable<IRepo<string>>)));
        var single = graph.GetNode(ScopeNode.Unkeyed(typeof(IRepo<string>)));

        var query = ScopeNode.Unkeyed(typeof(LessonQuery));
        var source = ScopeNode.Unkeyed(typeof(SourceArgs));
        ScopeNode[] both = [query, source];
        Assert.Equal(expected: both, actual: all.Closure.Seeds.AsEnumerable());
        var only = Assert.Single(single.Closure.Seeds);
        Assert.Equal(expected: source, actual: only);
    }

    private sealed class OptionalRepo(IRepo<string>? repo = null)
    {
        public IRepo<string>? Repo => repo;
    }

    /// <summary>Microsoft DI takes the registration for resolvable, and then fails to close it.</summary>
    [Fact]
    public void OptionalParameterWhoseConstraintTheTypeBreaksIsAnError()
    {
        static void Register(IServiceCollection services)
        {
            services.AddScoped(serviceType: typeof(IRepo<>), implementationType: typeof(ValueRepo<>));
            services.AddScoped<OptionalRepo>();
        }

        var services = new ServiceCollection();
        Register(services);
        using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();
        Assert.Throws<ArgumentException>(() => scope.ServiceProvider.GetService<OptionalRepo>());

        var node = GraphOf(Register).GetNode(ScopeNode.Unkeyed(typeof(OptionalRepo)));
        var issue = Assert.Single(node.Closure.Issues);
        Assert.Equal(expected: ScopePlanIssueKind.BrokenConstraint, actual: issue.Kind);
    }

    private abstract class Handler<T>;

    private sealed class ValueHandler<T> : Handler<T>
        where T : struct;

    [Fact]
    public void HandlerWhoseConstraintTheTypeBreaksIsNotPlannedAsUnregistered()
    {
        var graph = GraphOf(static s => s.AddScoped(
            serviceType: typeof(Handler<>),
            implementationType: typeof(ValueHandler<>)));

        var plan = graph.GetPlan(typeof(Handler<string>));
        var error = Assert.Single(plan.Errors);

        Assert.Equal(expected: ScopePlanIssueKind.BrokenConstraint, actual: error.Kind);
    }

    private sealed class SourceRepos<T>(SourceArgs source) : List<T>
    {
        public SourceArgs Source => source;
    }

    [Fact]
    public void CollectionRegisteredAsItselfIsNotBuiltFromItsElements()
    {
        var graph = GraphOf(static s =>
        {
            s.AddScoped<IRepo<string>, NeedsQuery<string>>();
            s.AddScoped<IEnumerable<IRepo<string>>, SourceRepos<IRepo<string>>>();
        });

        var all = graph.GetNode(ScopeNode.Unkeyed(typeof(IEnumerable<IRepo<string>>)));

        var seed = Assert.Single(all.Closure.Seeds);
        Assert.Equal(expected: typeof(SourceArgs), actual: seed.Type);
    }

    [Fact]
    public void AnyKeyRegistrationStandsInForAKeyWithoutItsOwn()
    {
        var graph = GraphOf(static s =>
        {
            s.AddKeyedScoped<IRepo<string>, NeedsSource>(KeyedService.AnyKey);
            s.AddKeyedScoped<IRepo<string>, NeedsQuery<string>>("own");
        });

        var any = graph.GetNode(new(typeof(IRepo<string>), "other"));
        var own = graph.GetNode(new(typeof(IRepo<string>), "own"));

        var anySeed = Assert.Single(any.Closure.Seeds);
        var ownSeed = Assert.Single(own.Closure.Seeds);
        Assert.Equal(expected: typeof(SourceArgs), actual: anySeed.Type);
        Assert.Equal(expected: typeof(LessonQuery), actual: ownSeed.Type);
    }
}
