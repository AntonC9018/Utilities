# Anton.Utilities.DependencyInjection.CommandDotNet

Gives [CommandDotNet](https://commanddotnet.bilal-fazlani.com) commands their constructor parameters
from `Microsoft.Extensions.DependencyInjection`, in a scope of their own for each run,
using [ScopePlans].

```csharp
var services = new ServiceCollection();
services.AddScopePlans();
services.AddSeed<Source>();
services.AddInitialized<Schedule, ScheduleLoader>(); // takes Source in its constructor
services.AddArguments<SourceArguments, Source>(a => new Source(a.Directory));
services.AddCommand<QueryCommands>();

var runner = new AppRunner<QueryCommands>();
await using (runner.UseServices(services))
{
    return await runner.RunAsync(args);
}

public sealed class SourceArguments : IArgumentModel
{
    [Option]
    public string Directory { get; set; } = "data";
}

public sealed class QueryCommands(
    ScopeForkFactory<QueryWorkflow> workflows,
    CancellationToken cancellation)
{
    public async Task Lessons(SourceArguments source)
    {
        // Loads Schedule from the directory in `source`, then creates QueryWorkflow with it.
        await using var scope = await workflows.OpenAsync(cancellation);
        scope.Handler.Run();
    }
}
```

## Shared arguments

`AddArguments` turns an argument class into a seed for every command that takes it.
The conversion runs when the command opens a workflow that may need the seed,
so the command handles what it throws. If nothing needs the seed, it does not run,
and a mistake in those arguments is not reported. A seed passed by hand to `OpenAsync` replaces it.

## Testing

```csharp
[Fact]
public void CommandsCanBeCreated()
{
    Assert.Empty(CreateAppServices().FindPlanErrors());
}
```

This checks every command registered with `AddCommand`, and every workflow it can open,
without creating any of them. To run a command with a fake value,
call `services.ReplaceScopeValue(schedule)` before `UseServices`.

## What to know

- A command that is not registered with `AddCommand` works as it does without this package,
  but it cannot take a type that a registered command takes in its constructor.
- A command cannot take a seed or a loaded value itself; the workflows it opens can.
- Run one command at a time: a CommandDotNet runner cannot run several in parallel.

[ScopePlans]: https://www.nuget.org/packages/Anton.Utilities.DependencyInjection.ScopePlans
