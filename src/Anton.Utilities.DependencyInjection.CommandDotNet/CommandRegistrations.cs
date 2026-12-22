using System.Collections.Immutable;
using Anton.Utilities.DependencyInjection.ScopePlans;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.CommandDotNet;

/// <param name="Type">The command class.</param>
/// <param name="Dependencies">Constructor parameter types that come from the invocation scope.</param>
internal sealed record CommandRegistration(Type Type, ImmutableArray<Type> Dependencies);

/// <param name="Arguments">The argument class it converts.</param>
/// <param name="Seed">The seed it makes.</param>
/// <param name="Supply">Adds the seed, made from an instance of the argument class once it is needed.</param>
internal sealed record ArgumentConverter(Type Arguments, Type Seed, Action<object, ScopeInputs> Supply);

/// <summary>
/// What <see cref="CommandServiceCollectionExtensions"/> recorded in the service collection, so it
/// can be read without building the container.
/// </summary>
internal sealed class CommandRegistrations
{
    private readonly HashSet<Type> _commands = [];
    private readonly HashSet<Type> _dependencies = [];
    private readonly Dictionary<Type, Dictionary<Type, ArgumentConverter>> _converters = [];

    public CommandRegistrations(IServiceCollection services)
    {
        var instances = services.Select(d => d.ImplementationInstance);
        foreach (var instance in instances)
        {
            switch (instance)
            {
                case CommandRegistration command:
                    _commands.Add(command.Type);
                    _dependencies.UnionWith(command.Dependencies);
                    break;
                case ArgumentConverter converter:
                    AddConverter(converter);
                    break;
            }
        }
    }

    /// <summary>Everything that some command takes from the invocation scope.</summary>
    public IReadOnlyCollection<Type> Dependencies => _dependencies;

    public IEnumerable<ArgumentConverter> Converters => _converters.Values.SelectMany(c => c.Values);

    public bool IsCommand(Type type)
    {
        return _commands.Contains(type);
    }

    public IEnumerable<ArgumentConverter> ConvertersOf(Type arguments)
    {
        if (_converters.TryGetValue(arguments, out var converters))
        {
            return converters.Values;
        }
        return [];
    }

    private void AddConverter(ArgumentConverter converter)
    {
        if (!_converters.TryGetValue(converter.Arguments, out var bySeed))
        {
            bySeed = [];
            _converters[converter.Arguments] = bySeed;
        }
        bySeed[converter.Seed] = converter;
    }
}
