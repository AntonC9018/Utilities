# Anton.Utilities.DependencyInjection.ScopePlans

This module and its CommandDotNet wiring give the code doing the work everything it needs through
its constructor.

## Language

### Code that runs

**Command**:
A class whose method the command line calls. It reads the arguments, opens a workflow and reports
the result.
_Avoid_: Endpoint, entry point

**Handler**:
The object a planned scope is opened for. It can be any class, and often is a workflow.
_Avoid_: Root, service

**Workflow**:
A handler that does the work of one command or one action in an app, without knowing who started it.
_Avoid_: Task, job, use case

### Scopes

**Root container**:
The one container an app has for as long as it runs. Every scope is created from it.
_Avoid_: Provider, host

**Invocation scope**:
The scope of one command run. It holds the command's own services, and workflows are opened from it.
_Avoid_: Command scope, request scope

**Planned scope**:
A scope opened for one handler, with every scope value the handler needs ready before it is created.
_Avoid_: Workflow scope, host scope

**Fork**:
A planned scope opened from another scope, its **parent**. It starts with the parent's seeds and
initialized values, except those replaced when it is opened, and never outlives the parent.
_Avoid_: Child scope, subscope, branch

**Fork factory**:
What a command or handler asks for in its constructor to open forks of its own scope for one kind of
handler.
_Avoid_: Opener, forker, workflow factory

### Values

**Scope value**:
A value that belongs to one scope and can differ between scopes. It is a seed, a derived value or an
initialized value.
_Avoid_: Context value, ambient value

**Seed**:
A scope value supplied from outside when a scope is opened, such as what the user asked for.
_Avoid_: Parameter, input argument

**Derived value**:
A scope value computed from other values straight away, with nothing to wait for.
_Avoid_: Computed value, projection

**Initialized value**:
A scope value that has to be loaded, possibly asynchronously, before the handler is created.
_Avoid_: Lazy value, async value

**Argument converter**:
Turns an argument class that several commands share into a seed, so each command does not have to
pass it by hand.
_Avoid_: Mapper, binder, adapter

**Scope resource**:
Something that must be closed, owned by the scope that opened it and closed after that scope's
forks.
_Avoid_: Disposable value

### Plans

**Scope plan**:
The list of what a handler needs: its seeds, and its initialized values in the order they are
loaded. It is worked out from constructors, without creating anything.
_Avoid_: Dependency graph, recipe

**Root plan**:
The plan of a handler that nothing registered can open, listed by hand so that a test checks it.
_Avoid_: Entry plan

**Plan error**:
A problem in a scope plan that means the handler can never be created, such as a service that is not
registered.
_Avoid_: Validation error

**Opaque dependency**:
A dependency whose own needs the plan cannot see, so a problem behind it only appears at run time.
_Avoid_: Dynamic dependency

**Hidden need**:
A need of an opaque dependency that was declared by hand, so the plan can include it.
_Avoid_: Implicit dependency
