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

public sealed class ScopePlansNotAddedException()
    : ScopePlanException("The services have no scope plans: call AddScopePlans before UseServices");
