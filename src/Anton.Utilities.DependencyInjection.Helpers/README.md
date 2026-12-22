# Anton.Utilities.DependencyInjection.Helpers

Registration helpers for `Microsoft.Extensions.DependencyInjection`.

## One class under several services

```csharp
services.Register<ScheduleStore>(ServiceLifetime.Scoped)
    .AsService(ServiceType.Create<IScheduleReader>())
    .AsService(ServiceType.Create<IScheduleWriter>());
```

`ScheduleStore`, `IScheduleReader` and `IScheduleWriter` resolve to the same instance in a scope.
With `ServiceLifetime.Transient`, each resolution makes a new one.

## Every closed form of a generic service

```csharp
// class LessonHandlers : IHandler<LessonAdded>, IHandler<LessonRemoved>
bool registered = services.RegisterImplementationsOfGenericService<LessonHandlers>(
    unboundServiceType: typeof(IHandler<>),
    lifetime: ServiceLifetime.Scoped);
```

Registers `IHandler<LessonAdded>` and `IHandler<LessonRemoved>`, sharing one instance.
It returns `false` when the class implements no form of the service;
`RegisterRequiredImplementationsOfGenericService` throws instead,
naming the marker interface you pass, the one that led to the class.

## Forwarding

Services that share an instance are registered with a `ForwardingDescriptor`, which names the class
they lead to, so tools that inspect the services can follow it. [ScopePlans] does.
You can add one yourself:

```csharp
services.Add(new ForwardingDescriptor(
    service: typeof(IScheduleReader),
    target: typeof(ScheduleStore),
    lifetime: ServiceLifetime.Scoped));
```

The container disposes a shared instance once for the class itself,
and once more for each forwarded service it was resolved as,
so its `Dispose` must be safe to repeat.

[ScopePlans]: https://www.nuget.org/packages/Anton.Utilities.DependencyInjection.ScopePlans
