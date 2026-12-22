using System.Collections.Immutable;
using System.Reflection;
using Anton.Utilities.DependencyInjection.ScopePlans;
using CommandDotNet;
using CommandDotNet.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.CommandDotNet;

public static class CommandServiceCollectionExtensions
{
    /// <summary>Parameters that CommandDotNet supplies to any command class itself.</summary>
    private static readonly ImmutableHashSet<Type> _suppliedByCommandDotNet =
    [
        typeof(CommandContext),
        typeof(IConsole),
        typeof(IEnvironment),
        typeof(CancellationToken),
    ];

    /// <summary>
    /// Registers a command class, whose constructor parameters then come from the invocation scope of
    /// each run. CommandDotNet creates the command and disposes it after that scope has ended, so a
    /// command should not own resources. Seeds and initialized values belong to the handlers it opens,
    /// so it cannot take them itself. Repeated calls are harmless.
    /// </summary>
    /// <remarks>
    /// A type the constructor takes can no longer be an argument of a command method.
    /// </remarks>
    public static IServiceCollection AddCommand<TCommand>(this IServiceCollection services)
        where TCommand : class
    {
        bool isAdded = services
            .Select(d => d.ImplementationInstance)
            .OfType<CommandRegistration>()
            .Any(c => c.Type == typeof(TCommand));
        if (isAdded)
        {
            return services;
        }
        var dependencies = DependenciesOf(typeof(TCommand));
        services.AddSingleton(new CommandRegistration(typeof(TCommand), dependencies));
        return services.AddExternalConsumer(typeof(TCommand), dependencies);
    }

    /// <summary>
    /// Turns the argument class <typeparamref name="TArguments"/> into the seed <typeparamref name="TSeed"/>
    /// for every scope that a command taking those arguments opens, so commands that share it do not
    /// pass the seed by hand. A value passed by hand replaces it.
    /// </summary>
    /// <param name="services">Must also register the seed with <c>AddSeed</c>.</param>
    /// <param name="convert">
    /// Runs when the command opens a scope that may need the seed, itself or in the forks it can open,
    /// so the command handles what it throws. Arguments that nothing needs are not converted, and a
    /// mistake in them is not reported. Adding another converter between the same two types replaces
    /// the earlier one.
    /// </param>
    public static IServiceCollection AddArguments<TArguments, TSeed>(
        this IServiceCollection services,
        Func<TArguments, TSeed> convert)
        where TArguments : class, IArgumentModel
        where TSeed : class
    {
        ArgumentNullException.ThrowIfNull(convert);
        var converter = new ArgumentConverter(
            Arguments: typeof(TArguments),
            Seed: typeof(TSeed),
            Supply: (arguments, inputs) => inputs.AddLazy(() => convert((TArguments) arguments)));
        return services.AddSingleton(converter);
    }

    private static ImmutableArray<Type> DependenciesOf(Type command)
    {
        var constructors = command.GetConstructors();
        if (constructors is not [var constructor])
        {
            throw new CommandConstructorCountException(command, constructors.Length);
        }
        var dependencies = ImmutableArray.CreateBuilder<Type>();
        foreach (var parameter in constructor.GetParameters())
        {
            var type = parameter.ParameterType;
            if (_suppliedByCommandDotNet.Contains(type))
            {
                continue;
            }
            bool isKeyed = parameter.IsDefined(typeof(FromKeyedServicesAttribute));
            if (isKeyed || type.IsValueType || type.IsByRef)
            {
                throw new UnsupportedCommandParameterException(command, parameter);
            }
            dependencies.Add(type);
        }
        return dependencies.ToImmutable();
    }
}
