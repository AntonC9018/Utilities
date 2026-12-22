using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Marks a scope-plan service that needs nothing from the scope, so a plan does not walk into it.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class ScopeInfrastructureAttribute : Attribute;

/// <summary>Services that exist without the app registering them: the container's own and those of scope plans.</summary>
internal static class ContainerServices
{
    /// <summary>The node's kind, or null when it is not one of these services. None of them is keyed.</summary>
    public static ScopeNodeKind? KindOf(ScopeNode node)
    {
        if (node.Key is not null)
        {
            return null;
        }
        var type = node.Type;
        if (type == typeof(IServiceProvider) || type == typeof(IServiceScopeFactory))
        {
            return ScopeNodeKind.ServiceLocator;
        }
        if (type == typeof(IServiceProviderIsService) || type == typeof(IServiceProviderIsKeyedService))
        {
            return ScopeNodeKind.Infrastructure;
        }
        if (type.IsDefined(typeof(ScopeInfrastructureAttribute), inherit: false))
        {
            return ScopeNodeKind.Infrastructure;
        }
        return null;
    }

    /// <summary>The handler a <see cref="ScopeForkFactory{THandler}"/> opens forks for, or null for any other type.</summary>
    public static Type? ForkedHandlerOf(Type type)
    {
        if (type.IsConstructedGenericType && type.GetGenericTypeDefinition() == typeof(ScopeForkFactory<>))
        {
            return type.GenericTypeArguments[0];
        }
        return null;
    }
}
