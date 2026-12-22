using System.Reflection;
using Anton.Utilities.DependencyInjection.ScopePlans;
using CommandDotNet;
using CommandDotNet.Builders;
using CommandDotNet.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.CommandDotNet;

/// <summary>Owns the container that a runner's registered commands get their dependencies from.</summary>
public sealed class CommandServices : IAsyncDisposable
{
    private static readonly MethodInfo _addResolver =
        typeof(CommandServices).GetMethod(nameof(AddResolver), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly IServiceCollection _services;
    private readonly Func<IServiceCollection, ServiceProvider> _buildContainer;
    private readonly CommandRegistrations _registrations;
    private readonly Lock _lock = new();
    private ServiceProvider? _container;
    private bool _isDisposed;

    internal CommandServices(IServiceCollection services, Func<IServiceCollection, ServiceProvider> buildContainer)
    {
        _services = services;
        _buildContainer = buildContainer;
        _registrations = new(services);
        foreach (var converter in _registrations.Converters)
        {
            if (!services.HasSeed(converter.Seed))
            {
                throw new ArgumentSeedNotRegisteredException(arguments: converter.Arguments, seed: converter.Seed);
            }
        }
    }

    internal void Attach(AppConfigBuilder builder)
    {
        foreach (var dependency in _registrations.Dependencies)
        {
            var addResolver = _addResolver.MakeGenericMethod(dependency);
            addResolver.Invoke(obj: null, [builder]);
        }
        builder.UseMiddleware(RunInInvocationScope, MiddlewareSteps.ResolveCommandClasses - 1);
    }

    /// <summary>CommandDotNet creates the command, and asks this for each of its constructor parameters.</summary>
    private static void AddResolver<T>(AppConfigBuilder builder)
        where T : class
    {
        builder.UseParameterResolver(static context =>
        {
            var scope = context.Services.GetOrDefault<InvocationScope>()
                ?? throw new CommandNotAddedException(typeof(T));
            return scope.Services.GetRequiredService<T>();
        });
    }

    private async Task<int> RunInInvocationScope(CommandContext context, ExecutionDelegate next)
    {
        var steps = context.InvocationPipeline.All.ToList();
        if (!steps.Any(IsRegistered))
        {
            return await next(context);
        }
        RejectUnregistered(steps);

        var scope = await InvocationScope.OpenAsync(GetContainer(), inputs => SupplyArguments(steps, inputs));
        int exitCode;
        try
        {
            context.Services.Add(scope);
            exitCode = await next(context);
        }
        catch (Exception failure)
        {
            var cleanup = new CleanupFailures();
            await cleanup.Run(scope.DisposeAsync);
            cleanup.ThrowIfAnyAlongside(Unwrap(failure));
            throw;
        }
        await scope.DisposeAsync();
        return exitCode;
    }

    /// <summary>
    /// CommandDotNet calls methods by reflection and unwraps only the outermost exception, so one
    /// paired with a cleanup failure would stay wrapped.
    /// </summary>
    private static Exception Unwrap(Exception failure)
    {
        while (failure is TargetInvocationException { InnerException: { } inner })
        {
            failure = inner;
        }
        return failure;
    }

    /// <summary>A command or interceptor method may be inherited, so its declaring type is not enough.</summary>
    private bool IsRegistered(InvocationStep step)
    {
        return step.Invocation.MethodInfo.ReflectedType is { } commandClass && _registrations.IsCommand(commandClass);
    }

    /// <summary>
    /// A registered interceptor opens the invocation scope for every step of the run, so without this an
    /// unregistered command would get its dependencies too, and no test would check them.
    /// </summary>
    private void RejectUnregistered(IEnumerable<InvocationStep> steps)
    {
        var dependencies = steps
            .Where(s => !IsRegistered(s))
            .SelectMany(s => MethodsCalledFor(s.Invocation.MethodInfo))
            .SelectMany(m => m.GetParameters())
            .Select(p => p.ParameterType);
        foreach (var dependency in dependencies)
        {
            if (_registrations.Dependencies.Contains(dependency))
            {
                throw new CommandNotAddedException(dependency);
            }
        }
    }

    /// <summary>CommandDotNet resolves the parameters of the command method like those of the constructor.</summary>
    private static IEnumerable<MethodBase> MethodsCalledFor(MethodInfo command)
    {
        var constructors = command.ReflectedType?.GetConstructors() ?? [];
        return constructors.Append<MethodBase>(command);
    }

    private void SupplyArguments(IEnumerable<InvocationStep> steps, ScopeInputs inputs)
    {
        foreach (var arguments in steps.SelectMany(s => s.Invocation.FlattenedArgumentModels))
        {
            foreach (var converter in _registrations.ConvertersOf(arguments.GetType()))
            {
                converter.Supply(arguments, inputs);
            }
        }
    }

    private ServiceProvider GetContainer()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            _container ??= _buildContainer(_services);
            return _container;
        }
    }

    public async ValueTask DisposeAsync()
    {
        ServiceProvider? container;
        lock (_lock)
        {
            _isDisposed = true;
            container = _container;
            _container = null;
        }
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }
}
