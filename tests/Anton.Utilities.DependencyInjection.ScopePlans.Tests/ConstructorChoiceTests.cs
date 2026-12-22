using Anton.Utilities.DependencyInjection.ScopePlans;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans.Tests;

/// <summary>
/// The plan has an error exactly when Microsoft DI cannot create the class, and otherwise needs what
/// the constructor it calls takes.
/// </summary>
public sealed class ConstructorChoiceTests
{
    public sealed class A;

    public sealed class B;

    public sealed class Missing;

    public interface IUnregistered;

    public sealed class Single(A a)
    {
        public A A => a;
    }

    public sealed class Nested
    {
        public Nested(A a) => _ = a;

        public Nested(A a, B b) => _ = (a, b);
    }

    public sealed class SameLength
    {
        public SameLength(A a) => _ = a;

        public SameLength(B b) => _ = b;
    }

    /// <summary>Only the container minds the parameter that the longer constructor does not take.</summary>
    public sealed class ShorterTakesSomethingElse
    {
        public ShorterTakesSomethingElse(A a, A other) => _ = (a, other);

        public ShorterTakesSomethingElse(B b) => _ = b;
    }

    /// <summary>Only the activator minds two constructors of the same length.</summary>
    public sealed class SameTypesSwapped
    {
        public SameTypesSwapped(A a, B b) => _ = (a, b);

        public SameTypesSwapped(B b, A a) => _ = (a, b);
    }

    public sealed class RivalCannotBeSatisfied
    {
        public RivalCannotBeSatisfied(A a) => _ = a;

        public RivalCannotBeSatisfied(Missing missing) => _ = missing;
    }

    public sealed class Marked
    {
        [ActivatorUtilitiesConstructor]
        public Marked(A a) => _ = a;

        public Marked(B b) => _ = b;
    }

    public sealed class MarkedCannotBeSatisfied
    {
        [ActivatorUtilitiesConstructor]
        public MarkedCannotBeSatisfied(Missing missing) => _ = missing;

        public MarkedCannotBeSatisfied(A a) => _ = a;
    }

    public sealed class MarkedTwice
    {
        [ActivatorUtilitiesConstructor]
        public MarkedTwice(A a) => _ = a;

        [ActivatorUtilitiesConstructor]
        public MarkedTwice(A a, B b) => _ = (a, b);
    }

    public sealed class OptionalRival
    {
        public OptionalRival(A a, Missing? missing = null) => _ = (a, missing);

        public OptionalRival(A a) => _ = a;
    }

    /// <summary>Microsoft DI's sort swaps the first two, and the second one is ambiguous when it comes first.</summary>
    public sealed class SortSwapsSameLength
    {
        public SortSwapsSameLength(A a, B b) => _ = (a, b);

        public SortSwapsSameLength(A a, A other) => _ = (a, other);

        public SortSwapsSameLength(A a, B b, Missing missing) => _ = (a, b, missing);
    }

    /// <summary>The same in the order that ends up creatable.</summary>
    public sealed class SortSwapsSameLengthBack
    {
        public SortSwapsSameLengthBack(A a, A other) => _ = (a, other);

        public SortSwapsSameLengthBack(A a, B b) => _ = (a, b);

        public SortSwapsSameLengthBack(A a, B b, Missing missing) => _ = (a, b, missing);
    }

    public sealed class NoPublicConstructor
    {
        private NoPublicConstructor()
        {
        }

        public static NoPublicConstructor Create() => new();
    }

    public abstract class Abstract;

    public sealed class AsksForBuiltIns(IServiceProviderIsService services, IServiceProviderIsKeyedService keyed)
    {
        public object Services => services;

        public object Keyed => keyed;
    }

    public sealed class AsksForKeyedBuiltIn([FromKeyedServices("key")] IServiceProviderIsService services)
    {
        public object Services => services;
    }

    public static TheoryData<Type> Creatable()
    {
        return new(
            typeof(Single),
            typeof(Nested),
            typeof(SameLength),
            typeof(ShorterTakesSomethingElse),
            typeof(SameTypesSwapped),
            typeof(RivalCannotBeSatisfied),
            typeof(Marked),
            typeof(MarkedCannotBeSatisfied),
            typeof(MarkedTwice),
            typeof(OptionalRival),
            typeof(SortSwapsSameLength),
            typeof(SortSwapsSameLengthBack),
            typeof(NoPublicConstructor),
            typeof(AsksForBuiltIns),
            typeof(AsksForKeyedBuiltIn));
    }

    [Theory]
    [MemberData(nameof(Creatable))]
    public void RegisteredClassIsPlannedAsTheContainerCreatesIt(Type type)
    {
        using var root = Build(services => services.AddScoped(type));
        AssertPlanMatches(root, type, services => services.GetRequiredService(type));
    }

    [Theory]
    [MemberData(nameof(Creatable))]
    [InlineData(typeof(Abstract))]
    [InlineData(typeof(IUnregistered))]
    public void UnregisteredRootIsPlannedAsTheActivatorCreatesIt(Type type)
    {
        using var root = Build(static _ => { });
        AssertPlanMatches(root, type, services => ActivatorUtilities.CreateInstance(services, type));
    }

    [Fact]
    public void AmbiguousConstructorNamesTheClassEvenBehindAConsumer()
    {
        using var root = Build(static services =>
        {
            services.AddScoped<SameLength>();
            services.AddScoped<Consumer>();
        });

        var error = Assert.Single(root.PlanOf<Consumer>().Errors);

        Assert.Equal(expected: ScopePlanIssueKind.AmbiguousConstructor, actual: error.Kind);
        Assert.Equal(expected: ScopeNode.Unkeyed(typeof(SameLength)), actual: error.Subject);
    }

    public sealed class Consumer(IEnumerable<SameLength> all)
    {
        public IEnumerable<SameLength> All => all;
    }

    private static void AssertPlanMatches(ServiceProvider root, Type type, Func<IServiceProvider, object> create)
    {
        using var scope = root.CreateScope();
        var failure = Record.Exception(() => create(scope.ServiceProvider));
        var plan = root.GetRequiredService<ScopePlanGraph>()
            .GetPlan(type);

        if (failure is null)
        {
            Assert.Empty(plan.Errors);
            var planned = plan.Closure.Issues
                .Where(i => i.Kind == ScopePlanIssueKind.LambdaRegistration)
                .Select(i => i.Related[0].Type)
                .ToHashSet();
            var created = root.GetRequiredService<HashSet<Type>>();
            Assert.Equal(expected: created, actual: planned);
        }
        else
        {
            Assert.NotEmpty(plan.Errors);
        }
    }

    private static ServiceProvider Build(Action<IServiceCollection> add)
    {
        var services = new ServiceCollection();
        services.AddScopePlans();
        var created = new HashSet<Type>();
        services.AddSingleton(created);
        services.AddScoped(_ => Create<A>());
        services.AddScoped(_ => Create<B>());
        add(services);
        return services.BuildServiceProvider(validateScopes: true);

        T Create<T>()
            where T : new()
        {
            created.Add(typeof(T));
            return new();
        }
    }
    /// <summary>Validation when the container is built does not catch it, because the registration is for any key.</summary>
    [Fact]
    public async Task ServiceKeyParameterOfAnotherTypeThanTheKeyIsAnError()
    {
        var services = ScopePlanFixture.CreateServices();
        services.AddKeyedScoped<NumberedService>(KeyedService.AnyKey);
        await using var root = services.Build();
        await using var scope = root.CreateAsyncScope();

        var numberPlan = root.PlanOf<TakesNumberKey>();
        var textPlan = root.PlanOf<TakesTextKey>();

        Assert.Empty(numberPlan.Errors);
        var error = Assert.Single(textPlan.Errors);
        Assert.Equal(expected: ScopePlanIssueKind.ServiceKeyType, actual: error.Kind);
        var numbered = scope.ServiceProvider.GetRequiredKeyedService<NumberedService>(5);
        Assert.Equal(expected: 5, actual: numbered.Number);
        Assert.Throws<InvalidOperationException>(Resolve);

        void Resolve()
        {
            scope.ServiceProvider.GetRequiredKeyedService<NumberedService>("text");
        }
    }

    private sealed class NumberedService([ServiceKey] int number)
    {
        public int Number => number;
    }

    private sealed class TakesNumberKey([FromKeyedServices(5)] NumberedService service)
    {
        public NumberedService Service => service;
    }

    private sealed class TakesTextKey([FromKeyedServices("text")] NumberedService service)
    {
        public NumberedService Service => service;
    }
}
