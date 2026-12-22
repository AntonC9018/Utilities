# Scope plans

- **Status:** accepted 2026-11-18, revised 2026-12-22 before the first stable release.
- **Scope:** the design of `Anton.Utilities.DependencyInjection.ScopePlans` and of its
  CommandDotNet wiring. The terms are defined in the [glossary].

## Problem

A workflow needs context values, such as a selected directory or data loaded from it,
deep in a dependency graph. Microsoft DI has no per-scope registrations, so the alternatives are
passing values through every layer, ambient state, or one container per invocation.

## Decision

### Building blocks

- **One root container per process.** Context is data supplied to scopes, never extra
  registrations. No private containers, and no containers built from runtime arguments.
- **Seeds** are raw inputs supplied when a scope opens. The caller owns them;
  the scope never disposes them. A keyed seed is consumed through `[FromKeyedServices]`
  by an ordinary service that stays unkeyed.
- **Derived values** are built synchronously by factory classes.
  Classes, not lambdas, so the plan can see their inputs.
- **Initialized values** are built asynchronously by initializer classes. They run when the scope
  opens, before the handler is created: in dependency order, and otherwise one after another in the
  order that constructors list them, so a cheap check that can fail can come before an expensive
  load. Cancellation is checked before each one and before the handler is created.
- **Replacement is explicit.** Registering a scope value twice throws. `RemoveScopeValue` removes
  the value and exactly the registrations it added. `ReplaceScopeValue` puts a fixed value in its
  place, which also wins over a supplied seed; tests use it for fakes.
- **Metadata lives in the service collection,** as singleton records next to the registrations they
  describe. The plan therefore sees what `RemoveAll` or `Replace` did: a value whose registration is
  no longer the one DI resolves is planned as an ordinary service, and can be added again.
- **The graph reads the collection that `AddScopePlans` was called on** when the container first
  builds it, and does not keep it. Registrations added only to a copy are not planned.
- **No reflection when opening a scope.** Slots have an untyped view,
  and registering an initializer keeps a typed call to it.

### Plans

- **A plan is worked out from constructors,** on first use, and kept. Plans share one node per type
  and key, so a part of the graph that many handlers use is stored once.
- **A handler need not be registered.** It is then created from its constructor and disposed by its
  scope. For every other consumer it stays missing, so a plan never depends on planning order.
- **Cycles** are one error each, reported the same whichever handler reached them first.
- **Opaque spots are warnings, not errors.** Injected service providers and lambda registrations
  fail only at run time if something is missing. Every consumer is named,
  and so is a handler that a lambda builds itself.
- **Forwarded services are not opaque.** A `ForwardingDescriptor` names its target, and lives in the
  Helpers package, so registering one class under several services needs no knowledge of plans.
- **Hidden needs** declare what opaque code resolves. They belong to the class whose code it is, or
  to the service of a lambda. Naming the service of a class instead is an error,
  because one service can have several implementations. So is naming a seed, which nothing builds.
- **Errors come before any work:** a plan error, a missing seed, a null value or a supplied value
  that is not a seed is rejected before anything is loaded. Converters run after these checks.
- **Scope values must not be disposable,** because Microsoft DI disposes whatever a lambda
  registration returns, in every scope that resolved it. An initializer adds what it opened to
  `ScopeResources` and returns a value that uses it.
- **Plans stop at singletons,** which cannot depend on scoped values.
- **The graph is internal.** `ScopePlan` exposes the seeds, steps, errors and warnings.

### Checking plans in a test

- `FindPlanErrors` starts from the fork factories that registered services and commands take, and
  from the handlers listed with `AddRootPlan`, and follows forks from there.
- `AddRootPlan` is separate from registering a service, and optional: a handler that is opened with
  `OpenScopeAsync` and not listed works, and only goes unchecked.
- Checking every registered class instead was rejected, because a class that is never a handler may
  rightly need values that only another scope has.

### Forks

- **Children that always run with the parent are constructor parameters.** A fork is for other
  inputs, repeated runs or conditional execution.
- **Forks inherit** seeds and initialized values by reference, including those their own plan does
  not need, so that their own forks can inherit them. Derived values and ordinary scoped services
  are created in each scope.
- **Reloading.** When a fork replaces a seed the parent had, the initialized values built from it
  are loaded again, and so are those with an opaque dependency, which may depend on it.
  Nothing else is. The new seed is not compared with the replaced one ([idea #14][14]).
- **`OpenScopeAsync` always opens an independent scope,** even from the services of another scope,
  as `CreateScope` does in Microsoft DI. Only a `ScopeForkFactory` makes a fork.
- **Fork factories and planned scopes cannot be faked,** so tests run the real lifetimes.
- **Accepted limitation:** inherited values are shared, so they should be immutable.

### Ending a scope

- **Whoever opens a scope disposes it.** Forks never outlive their parent: a parent that ends with a
  fork still open ends the fork, then throws `ForkLeftOpenException`.
- **A scope ends once,** through one operation shared by its owner and its parent: open forks
  (waiting for any still opening), then a handler it created and its services, then its resources,
  last added first.
- **An `InvocationScope` ends the same way.** A plain Microsoft DI scope also ends its forks,
  but a service that fails to dispose can stop that early.
- **Once a scope starts ending, opening a fork from it fails** with `ParentScopeEndedException`.
  A fork that was still opening is not returned; its opener ends it and gets that exception, while
  the parent waits.
- **Every step is attempted.** Failures are reported together, once, to whoever started the ending.
  When cleaning up after a failure fails too, `CleanupAfterFailureException` pairs the two, and the
  first failure decides the outcome.

### Commands

- Each run of a registered command gets an invocation scope, and its constructor parameters come
  from it. An unregistered command that takes one of these services is an error,
  even below a registered interceptor.
- Argument classes that commands share become seeds through converters. A converter runs only when
  the opened handler, or one it can open, needs the seed or hides what it needs.
  The cost is that a mistake in arguments nobody needs is not reported.

### Packages

- **Helpers** knows nothing of plans, **ScopePlans** depends on it, and **CommandDotNet** depends on
  ScopePlans. The former `Anton.Utilities.DependencyInjection`, which held the first two,
  gets no new versions: its name suggested a package that includes all of them.

## Rejected

- Lazy `Deferred<T>` values and explicit initialization calls: conditional loads happen inside
  single steps, where a local `Lazy<T>` is enough, and conditional workflows fork.
- Forks that outlive their parent: too complicated for the known cases.

## Deferred

- Keyed derived and initialized values.
- Running initializers in parallel.
- A source generator that produces plans at compile time.
- An option to load a value again in every fork.

[glossary]: ../../src/Anton.Utilities.DependencyInjection.ScopePlans/GLOSSARY.md
[14]: https://github.com/AntonC9018/Utilities/issues/14
