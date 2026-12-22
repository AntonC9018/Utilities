# Anton.Utilities.DependencyInjection.ScopePlans

Scopes for `Microsoft.Extensions.DependencyInjection` that load what a class needs,
possibly asynchronously, before creating it. A class takes loaded values in its constructor,
and a test can check that everything it needs is registered.

```csharp
var services = new ServiceCollection();
services.AddScopePlans();
services.AddSeed<Source>();
services.AddInitialized<Schedule, ScheduleLoader>();
services.AddDerived<Teachers, TeachersFactory>();
await using var root = services.BuildServiceProvider(validateScopes: true);

await using var scope = await root.OpenScopeAsync<Report>(
    inputs => inputs.Add(new Source("data")),
    cancellationToken);
scope.Handler.Print();

record Source(string Directory);
record Schedule(string[] Lessons);
record Teachers(int Count);

// Loaded before Report is created, because Report takes Schedule.
class ScheduleLoader(Source source) : IInitializer<Schedule>
{
    public async ValueTask<Schedule> InitializeAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(source.Directory, "lessons.txt");
        return new(await File.ReadAllLinesAsync(path, cancellationToken));
    }
}

// Computed from other values, with nothing to wait for.
class TeachersFactory(Schedule schedule) : IFactory<Teachers>
{
    public Teachers Create() => new(schedule.Lessons.Distinct().Count());
}

// Needs no registration of its own.
class Report(Schedule schedule, Teachers teachers)
{
    public void Print()
    {
        Console.WriteLine($"{schedule.Lessons.Length} lessons, {teachers.Count} teachers");
    }
}
```

Only what `Report` needs is loaded, in the order that constructors list it.
A missing registration or seed fails before anything is loaded.

The terms are defined in the [glossary], and the design is explained in its [decision record].

## Opening a scope from another scope

Take a `ScopeForkFactory<T>` in the constructor:

```csharp
class CompareYears(Schedule current, ScopeForkFactory<Report> reports)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Shares the schedule that is already loaded.
        await using var same = await reports.OpenAsync(cancellationToken);

        // Loads another schedule, because its seed is replaced.
        await using var previous = await reports.OpenAsync(
            inputs => inputs.Add(new Source("data/previous")),
            cancellationToken);
    }
}
```

A fork inherits the seeds and loaded values of the scope that opens it, and must be disposed before
that scope ends. `OpenScopeAsync` opens an independent scope instead, even from the services of
another scope.

## Testing

```csharp
services.AddRootPlan<Report>(); // next to the app's registrations

[Fact]
public void EverythingIsRegistered()
{
    Assert.Empty(CreateAppServices().FindPlanErrors());
}
```

`FindPlanErrors` creates nothing. It checks every handler listed with `AddRootPlan`,
and every handler that a registered service, or another checked handler, takes a
`ScopeForkFactory` for. A handler that is only opened with `OpenScopeAsync` works without being
listed, but is not checked.

To run a class with a fake value, replace the value and open the class through the container:

```csharp
var services = CreateAppServices();
services.ReplaceScopeValue(new Schedule(["Maths", "Physics"]));
await using var root = services.BuildServiceProvider(validateScopes: true);

// ScheduleLoader does not run, and Source is no longer needed.
await using var scope = await root.OpenScopeAsync<Report>(cancellationToken);
```

`ScopeForkFactory` and `PlannedScope` cannot be faked, so a test always runs the real lifetimes.

## What to know

- **Dependencies the plan cannot see.** The plan reads constructors. A class that takes
  `IServiceProvider`, or that a lambda builds, gives a warning instead of an error, because what it
  needs is only known at run time. Prefer registering by class, and
  `AsService` from the Helpers package over a forwarding lambda. Otherwise, declare the need with
  `AddHiddenNeeds<Implementation, Need>()`, so that it is loaded in time.
- **When a fork loads again.** Replacing a seed reloads the values built from it,
  and those with a dependency the plan cannot see. A seed that the parent did not have
  replaces nothing.
- **Values are shared** between a scope and its forks, so make them immutable.
- **Values cannot be disposable.** An initializer that opens something adds it to `ScopeResources`,
  with `AddDisposable` or `AddAsyncDisposable`, and returns a value that uses it.
  It is closed when the scope ends, after its forks.
- **Singletons are not followed,** because they cannot depend on values of a scope.
- **`ScopeForkFactory` is scoped,** so resolve it from a scope, not from the root container.
  A scope you create yourself must be a `CreateAsyncScope`, because its forks end asynchronously.

[glossary]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.DependencyInjection.ScopePlans/GLOSSARY.md
[decision record]: https://github.com/AntonC9018/Utilities/blob/main/docs/decisions/scope-plans.md
