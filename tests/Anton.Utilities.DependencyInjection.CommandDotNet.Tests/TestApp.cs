using System.Diagnostics.CodeAnalysis;
using Anton.Utilities.DependencyInjection.ScopePlans;
using CommandDotNet;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.CommandDotNet.Tests;

public sealed record Source(string Directory);

public sealed record Schedule(string Directory);

public sealed class ScheduleLoader(Source source) : IInitializer<Schedule>
{
    public ValueTask<Schedule> InitializeAsync(CancellationToken cancellation)
    {
        return ValueTask.FromResult(new Schedule(source.Directory));
    }
}

public sealed class QueryHandler(Schedule schedule)
{
    public string Directory => schedule.Directory;
}

public sealed class UnrelatedHandler;

/// <summary>What happened in one test app, in order.</summary>
public sealed class EventLog
{
    private readonly Lock _lock = new();
    private readonly List<string> _events = [];

    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_lock)
            {
                return [.. _events];
            }
        }
    }

    public void Add(string value)
    {
        lock (_lock)
        {
            _events.Add(value);
        }
    }
}

/// <summary>Whether ending a run's services fails.</summary>
public sealed record TeardownMode(bool Fails);

public sealed class RunCounter
{
    private int _count;

    public int Next()
    {
        return ++_count;
    }
}

/// <summary>Scoped, so each run has its own.</summary>
public sealed class RunService(EventLog log, TeardownMode mode, RunCounter counter) : IDisposable
{
    public int Number { get; } = counter.Next();

    public void Dispose()
    {
        log.Add("ended");
        if (mode.Fails)
        {
            throw new TeardownFailedException();
        }
    }
}

public sealed class CommandFailedException() : Exception("The command failed");

public sealed class TeardownFailedException() : Exception("The teardown failed");

public sealed class ConversionFailedException() : Exception("The arguments cannot be converted");

[SuppressMessage("Design", "CA1034", Justification = "CommandDotNet finds nested command classes.")]
public sealed class App
{
    [Subcommand]
    public QueryCommands? Queries { get; set; }

    [Subcommand]
    public GuardedCommands? Guarded { get; set; }

    [Subcommand]
    public PlainCommands? Plain { get; set; }

    [Subcommand]
    public ForgottenCommands? Forgotten { get; set; }
}

public sealed class SourceArguments : IArgumentModel
{
    [Option]
    public string Dir { get; set; } = "default";
}

public sealed class WrappingArguments : IArgumentModel
{
    public SourceArguments Source { get; set; } = null!;
}

public abstract class CommandsBase(EventLog log)
{
    public void Inherited()
    {
        log.Add("inherited");
    }
}

[Command("query")]
public sealed class QueryCommands(
    ScopeForkFactory<QueryHandler> handlers,
    ScopeForkFactory<UnrelatedHandler> unrelated,
    RunService service,
    EventLog log,
    CancellationToken cancellation)
    : CommandsBase(log)
{
    private readonly EventLog _log = log;

    public Task Run(SourceArguments source)
    {
        _ = source;
        return QueryAsync(static _ => { });
    }

    public Task Nested(WrappingArguments arguments)
    {
        _ = arguments;
        return QueryAsync(static _ => { });
    }

    public Task ByHand(SourceArguments source)
    {
        _ = source;
        return QueryAsync(static s => s.Add(new Source("by hand")));
    }

    public Task WithoutArguments()
    {
        return QueryAsync(static _ => { });
    }

    public async Task OpenUnrelated(SourceArguments source)
    {
        _ = source;
        await using var scope = await unrelated.OpenAsync(cancellation);
        _log.Add("opened");
    }

    public async Task ReportBadArguments(SourceArguments source)
    {
        _ = source;
        try
        {
            await QueryAsync(static _ => { });
        }
        catch (ConversionFailedException)
        {
            _log.Add("reported");
        }
    }

    public int Exit(int code)
    {
        return code;
    }

    public void Fail()
    {
        throw new CommandFailedException();
    }

    public void ShowService()
    {
        _log.Add($"service {service.Number}");
    }

    private async Task QueryAsync(Action<ScopeInputs> inputs)
    {
        await using var scope = await handlers.OpenAsync(inputs, cancellation);
        _log.Add(scope.Handler.Directory);
    }
}

/// <summary>Registered because of its interceptor; its subcommand is not.</summary>
[Command("guarded")]
public sealed class GuardedCommands(RunService service, EventLog log)
{
    [Subcommand]
    public PlainCommands? Plain { get; set; }

    [Subcommand]
    public ForgottenCommands? Forgotten { get; set; }

    public async Task<int> Intercept(InterceptorExecutionDelegate next, SourceArguments source)
    {
        _ = service;
        log.Add($"before {source.Dir}");
        var exitCode = await next();
        log.Add("after");
        return exitCode;
    }
}

[Command("plain")]
public sealed class PlainCommands
{
    public void TakeService(RunService service)
    {
        _ = service;
    }

    public int Run()
    {
        return 3;
    }
}

/// <summary>Takes a service, but is not registered.</summary>
[Command("forgotten")]
public sealed class ForgottenCommands(RunService service)
{
    public void Run()
    {
        _ = service;
    }
}
