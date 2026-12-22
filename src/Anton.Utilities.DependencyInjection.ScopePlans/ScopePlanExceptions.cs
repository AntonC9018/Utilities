using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>
/// Every exception scope plans throw. Not an <see cref="InvalidOperationException"/>, because some
/// report a failed cleanup rather than a misuse.
/// </summary>
public abstract class ScopePlanException : Exception
{
    protected ScopePlanException(string message)
        : base(message)
    {
    }

    protected ScopePlanException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class ScopePlansNotAddedException()
    : ScopePlanException("The services have no scope plans: call AddScopePlans first");

public sealed class ScopeValueNotAvailableException(Type valueType)
    : ScopePlanException(
        $"{valueType.Name} is not available: open the scope with a plan, or declare a need the plan cannot see with AddHiddenNeeds")
{
    public Type ValueType { get; } = valueType;
}

public sealed class ScopeValueAlreadyFilledException(Type valueType)
    : ScopePlanException($"{valueType.Name} is already filled in this scope")
{
    public Type ValueType { get; } = valueType;
}

public sealed class ScopePlanErrorsException(Type root, ImmutableArray<ScopePlanIssue> errors)
    : ScopePlanException($"The plan for {root.Name} has errors: {string.Join("; ", errors)}")
{
    public Type Root { get; } = root;
    public ImmutableArray<ScopePlanIssue> Errors { get; } = errors;
}

public sealed class MissingSeedsException(Type root, ImmutableArray<ScopeNode> seeds)
    : ScopePlanException($"{root.Name} needs seeds [{string.Join(", ", seeds)}]; nothing was initialized")
{
    public Type Root { get; } = root;
    public ImmutableArray<ScopeNode> Seeds { get; } = seeds;
}

/// <summary>
/// Microsoft DI would dispose a disposable value in every scope that resolves it, including
/// borrowing forks.
/// </summary>
public sealed class DisposableScopeValueException(ScopeNode node)
    : ScopePlanException($"{node} is disposable; register its resource with ScopeResources instead")
{
    public ScopeNode Node { get; } = node;
}

public sealed class NullSeedException(ScopeNode seed)
    : ScopePlanException($"The value supplied for the seed {seed} is null")
{
    public ScopeNode Seed { get; } = seed;
}

/// <param name="producer">The factory or initializer that returned null.</param>
public sealed class NullScopeValueException(ScopeNode value, Type producer)
    : ScopePlanException($"{producer.Name} returned null for {value}")
{
    public ScopeNode Value { get; } = value;
    public Type Producer { get; } = producer;
}

public sealed class ForkLeftOpenException(ImmutableArray<Type> forks)
    : ScopePlanException(
        $"A scope ended with open forks [{string.Join(", ", forks.Select(f => f.Name))}]; dispose each fork you open")
{
    public ImmutableArray<Type> Forks { get; } = forks;
}

/// <summary>Every ending step was still attempted; <see cref="Failures"/> holds each failure.</summary>
public sealed class ScopeCleanupException(ImmutableArray<Type> forksLeftOpen, ImmutableArray<Exception> failures)
    : ScopePlanException(
        $"Ending a scope failed {failures.Length} time(s); forks left open: [{string.Join(", ", forksLeftOpen.Select(f => f.Name))}]",
        new AggregateException(failures))
{
    public ImmutableArray<Type> ForksLeftOpen { get; } = forksLeftOpen;

    public ImmutableArray<Exception> Failures { get; } = failures;
}

public sealed class UnregisteredSeedsException(Type root, ImmutableArray<ScopeNode> seeds)
    : ScopePlanException($"{root.Name} was supplied [{string.Join(", ", seeds)}], which are not registered seeds")
{
    public Type Root { get; } = root;
    public ImmutableArray<ScopeNode> Seeds { get; } = seeds;
}

/// <summary>A cycle component did not lead back to its first member; a bug in scope plans.</summary>
internal sealed class CyclePathNotFoundException(ScopeNode start)
    : ScopePlanException($"The cycle component of {start} does not lead back to it")
{
    public ScopeNode Start { get; } = start;
}

public sealed class SelfProducedScopeValueException(Type valueType)
    : ScopePlanException($"{valueType.Name} cannot be its own factory or initializer")
{
    public Type ValueType { get; } = valueType;
}

public sealed class ParentScopeEndedException(Type fork)
    : ScopePlanException($"Cannot open a fork for {fork.Name}: its parent scope has started ending")
{
    public Type Fork { get; } = fork;
}

/// <summary>The caller still owns the rejected resource.</summary>
public sealed class ScopeResourcesClosedException(Type resourceType)
    : ScopePlanException($"Cannot add {resourceType.Name}: the scope's resources are already closed")
{
    public Type ResourceType { get; } = resourceType;
}

/// <summary>
/// An operation failed, and cleaning up after it failed too. <see cref="Failure"/> is the
/// operation's own failure, which decides the outcome; <see cref="CleanupExceptions"/> are reported
/// alongside it, in the order they happened.
/// </summary>
/// <remarks>
/// <see cref="Failure"/> is never one of these itself, so <see cref="FailureOf"/> always reaches the
/// failure that decides the outcome.
/// </remarks>
public sealed class CleanupAfterFailureException : ScopePlanException
{
    private CleanupAfterFailureException(Exception failure, ImmutableArray<Exception> cleanupExceptions)
        : base($"{failure.Message} Cleaning up afterwards failed {cleanupExceptions.Length} time(s).", failure)
    {
        Failure = failure;
        CleanupExceptions = cleanupExceptions;
    }

    public Exception Failure { get; }

    public ImmutableArray<Exception> CleanupExceptions { get; }

    /// <summary>
    /// Pairs <paramref name="failure"/> with <paramref name="cleanupExceptions"/>. A failure that
    /// already carries cleanup failures keeps its own failure and gains the new ones after its own.
    /// </summary>
    public static CleanupAfterFailureException Create(Exception failure, ImmutableArray<Exception> cleanupExceptions)
    {
        if (failure is CleanupAfterFailureException paired)
        {
            return new(paired.Failure, [.. paired.CleanupExceptions, .. cleanupExceptions]);
        }

        return new(failure, cleanupExceptions);
    }

    /// <summary>The failure that decides the outcome of <paramref name="error"/>: its own unless it pairs one with cleanup failures.</summary>
    public static Exception FailureOf(Exception error)
    {
        if (error is CleanupAfterFailureException paired)
        {
            return paired.Failure;
        }

        return error;
    }
}

public sealed class DuplicateScopeValueException(ScopeNode value)
    : ScopePlanException($"{value} is already registered as a scope value; remove it with RemoveScopeValue first")
{
    public ScopeNode Value { get; } = value;
}

public sealed class AnyKeySeedException(Type type)
    : ScopePlanException($"The seed {type} needs a key of its own; KeyedService.AnyKey matches every key")
{
    public Type Type { get; } = type;
}

public sealed class ScopeValueNotRegisteredException(ScopeNode value)
    : ScopePlanException($"{value} is not registered as a scope value")
{
    public ScopeNode Value { get; } = value;
}

/// <summary>A scope value lacks the slot or initializer its use requires; a bug in scope plans.</summary>
internal sealed class MissingScopeValuePartException(ScopeNode value, string part)
    : ScopePlanException($"{value} has no registered {part}")
{
    public ScopeNode Value { get; } = value;
    public string Part { get; } = part;
}
