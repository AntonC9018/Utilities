using System.Collections.Immutable;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <param name="Inputs">What the constructor takes from the container.</param>
/// <param name="Problem">Why no constructor can be chosen, or null.</param>
internal readonly record struct ConstructorChoice(ImmutableArray<ScopeNode> Inputs, ScopePlanIssueKind? Problem);

/// <summary>
/// Picks and reads the constructor Microsoft DI would call. When none can be satisfied, the longest
/// one is read, so the plan reports what is missing.
/// </summary>
internal sealed class ConstructorReader(Func<ScopeNode, bool> canResolve)
{
    /// <summary>
    /// An implementation the container creates: the longest constructor it can satisfy. Another one it
    /// can satisfy is ambiguous unless the chosen one takes all of its parameter types.
    /// </summary>
    public ConstructorChoice ReadRegistered(Type implementation, object? key)
    {
        var constructors = ConstructorsOf(implementation);
        if (constructors.Length == 0)
        {
            return WithoutConstructor();
        }
        var satisfiable = constructors
            .Where(c => CanSatisfy(c, key))
            .ToList();
        if (satisfiable.Count == 0)
        {
            return Read(constructors[0], key, isAmbiguous: false);
        }
        var choice = Read(satisfiable[0], key, isAmbiguous: IsAmbiguous(satisfiable));
        // Microsoft DI looks at every constructor, and throws at the first such parameter.
        if (satisfiable.Any(c => HasServiceKeyOfAnotherType(c, key)))
        {
            return new(choice.Inputs, ScopePlanIssueKind.ServiceKeyType);
        }
        return choice;
    }

    private static bool IsAmbiguous(List<ConstructorInfo> satisfiable)
    {
        var chosenTypes = ParameterTypes(satisfiable[0]);
        return satisfiable.Skip(1)
            .SelectMany(ParameterTypes)
            .Except(chosenTypes)
            .Any();
    }

    private static IEnumerable<Type> ParameterTypes(ConstructorInfo constructor)
    {
        return constructor.GetParameters()
            .Select(p => p.ParameterType);
    }

    /// <summary>Microsoft DI passes the key only to a parameter of exactly its type, or of type object.</summary>
    private static bool HasServiceKeyOfAnotherType(ConstructorInfo constructor, object? key)
    {
        // A service registered for any key gets the one it is resolved with.
        if (key is null || key == KeyedService.AnyKey)
        {
            return false;
        }
        Type[] accepted = [typeof(object), key.GetType()];
        var keyParameters = constructor.GetParameters()
            .Where(p => p.IsDefined(typeof(ServiceKeyAttribute)));
        foreach (var parameter in keyParameters)
        {
            if (!accepted.Contains(parameter.ParameterType))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// An unregistered type that <see cref="ActivatorUtilities"/> creates: the constructor marked
    /// with <see cref="ActivatorUtilitiesConstructorAttribute"/>, or else the longest one that can
    /// be satisfied, which must be the only one of its length.
    /// </summary>
    public ConstructorChoice ReadActivated(Type type)
    {
        var constructors = ConstructorsOf(type);
        if (constructors.Length == 0)
        {
            return WithoutConstructor();
        }
        var marked = constructors
            .Where(c => c.IsDefined(typeof(ActivatorUtilitiesConstructorAttribute), inherit: false))
            .ToList();
        if (marked.Count > 0)
        {
            return Read(marked[0], key: null, isAmbiguous: marked.Count > 1);
        }
        var satisfiable = constructors
            .Where(c => CanSatisfy(c, parentKey: null))
            .ToList();
        if (satisfiable.Count == 0)
        {
            return Read(constructors[0], key: null, isAmbiguous: false);
        }
        int length = ParameterCount(satisfiable[0]);
        bool isAmbiguous = satisfiable.Skip(1).Any(c => ParameterCount(c) == length);
        return Read(satisfiable[0], key: null, isAmbiguous);
    }

    /// <summary>Longest first. Empty for a type that cannot be created, such as an interface.</summary>
    private static ConstructorInfo[] ConstructorsOf(Type type)
    {
        if (type.IsAbstract)
        {
            return [];
        }
        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        // Microsoft DI sorts with this too. It may reorder constructors of the same length, and the
        // first one that can be satisfied is chosen.
        Array.Sort(constructors, static (left, right) => ParameterCount(right) - ParameterCount(left));
        return constructors;
    }

    private static int ParameterCount(ConstructorInfo constructor)
    {
        var parameters = constructor.GetParameters();
        return parameters.Length;
    }

    private static ConstructorChoice WithoutConstructor()
    {
        return new([], ScopePlanIssueKind.NoConstructor);
    }

    private ConstructorChoice Read(ConstructorInfo constructor, object? key, bool isAmbiguous)
    {
        ImmutableArray<ScopeNode> inputs =
        [
            .. constructor.GetParameters()
                .Where(p => IsRequired(p, key))
                .Select(p => ParameterNode(p, key)),
        ];
        ScopePlanIssueKind? problem = isAmbiguous ? ScopePlanIssueKind.AmbiguousConstructor : null;
        return new(inputs, problem);
    }

    private bool CanSatisfy(ConstructorInfo constructor, object? parentKey)
    {
        return constructor.GetParameters()
            .All(p => !IsRequired(p, parentKey) || canResolve(ParameterNode(p, parentKey)));
    }

    // Optional parameters that cannot be resolved get their default value; [ServiceKey]
    // parameters of a keyed service receive the key itself.
    private bool IsRequired(ParameterInfo parameter, object? parentKey)
    {
        if (parentKey is not null && parameter.IsDefined(typeof(ServiceKeyAttribute)))
        {
            return false;
        }
        if (!parameter.HasDefaultValue)
        {
            return true;
        }
        if (canResolve(ParameterNode(parameter, parentKey)))
        {
            return true;
        }
        return false;
    }

    private static ScopeNode ParameterNode(ParameterInfo parameter, object? parentKey)
    {
        return new(parameter.ParameterType, ParameterKey(parameter, parentKey));
    }

    private static object? ParameterKey(ParameterInfo parameter, object? parentKey)
    {
        var attribute = parameter.GetCustomAttribute<FromKeyedServicesAttribute>();
        return attribute?.LookupMode switch
        {
            null or ServiceKeyLookupMode.NullKey => null,
            ServiceKeyLookupMode.InheritKey => parentKey,
            _ => attribute.Key,
        };
    }
}
