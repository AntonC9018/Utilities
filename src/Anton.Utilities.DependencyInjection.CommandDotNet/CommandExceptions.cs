using System.Reflection;
using Anton.Utilities.DependencyInjection.ScopePlans;

namespace Anton.Utilities.DependencyInjection.CommandDotNet;

public sealed class CommandConstructorCountException(Type command, int count)
    : ScopePlanException($"{command.Name} has {count} public constructors; a command needs exactly one")
{
    public Type Command { get; } = command;
    public int Count { get; } = count;
}

/// <summary>CommandDotNet supplies constructor parameters by their type alone, and only reference types.</summary>
public sealed class UnsupportedCommandParameterException(Type command, ParameterInfo parameter)
    : ScopePlanException(
        $"{command.Name} cannot take {parameter.ParameterType.Name} {parameter.Name}: a command's parameters must be unkeyed classes or interfaces")
{
    public Type Command { get; } = command;
    public ParameterInfo Parameter { get; } = parameter;
}

/// <summary>
/// CommandDotNet offers every command the types that some added command takes. They come from the
/// invocation scope, which only the added ones have.
/// </summary>
public sealed class CommandNotAddedException(Type dependency)
    : ScopePlanException($"The command takes {dependency.Name} from the services, but was not registered with AddCommand")
{
    public Type Dependency { get; } = dependency;
}

public sealed class ArgumentSeedNotRegisteredException(Type arguments, Type seed)
    : ScopePlanException($"{arguments.Name} is converted to {seed.Name}, which is not registered: call AddSeed for it")
{
    public Type Arguments { get; } = arguments;
    public Type Seed { get; } = seed;
}
