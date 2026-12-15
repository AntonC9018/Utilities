using System.Collections.Immutable;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>How a request to end a scope relates to the one ending operation it shares.</summary>
/// <param name="Completion">The scope's failure to end cleanly, or null.</param>
/// <param name="StartedHere">Whether this request started the ending; later requests only wait.</param>
internal readonly record struct ScopeEnding(Task<Exception?> Completion, bool StartedHere)
{
    /// <summary>Waits for the ending; only the request that started it reports its failure.</summary>
    public async ValueTask ThrowIfStartedHereAndFailed()
    {
        var failure = await Completion;
        if (StartedHere && failure is not null)
        {
            throw failure;
        }
    }
}

/// <summary>
/// Per-scope bookkeeping: the values a fork can inherit, open forks and resources.
/// A scope ends once, through <see cref="EndAsync"/>, whoever asks first. An <see cref="OwnedScope"/>
/// is ended by its owner or its parent, and disposes its services as one step of that ending.
/// A raw Microsoft DI scope has no such owner: it ends when the container disposes it, which a
/// failing service can prevent.
/// </summary>
/// <remarks>Public only because the container creates <see cref="ScopeForkFactory{THandler}"/> from it.</remarks>
public sealed class ScopeState : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly HashSet<ScopeState> _openForks = [];
    private readonly TaskCompletionSource _openSettled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ScopeState? _parent;
    private Type? _root;
    private Func<CleanupFailures, ValueTask>? _disposeServices;
    private TaskCompletionSource<Exception?>? _ending;
    private ImmutableDictionary<ScopeNode, object> _values = ImmutableDictionary<ScopeNode, object>.Empty;

    /// <summary>
    /// A snapshot of the seeds and initialized values filled so far. Only this scope's opening adds
    /// to it, while forks of this scope may read it from other threads.
    /// </summary>
    internal ImmutableDictionary<ScopeNode, object> Values => Volatile.Read(ref _values);

    /// <summary>Supplies seeds to every fork opened directly from this scope, before the opener's own.</summary>
    internal Action<ScopeInputs>? SharedInputs { get; set; }

    internal ScopeResources Resources { get; } = new();

    /// <summary>
    /// Makes ending this scope dispose its services with <paramref name="disposeServices"/>, after
    /// the forks and before the resources.
    /// </summary>
    internal void UseServicesTeardown(Func<CleanupFailures, ValueTask> disposeServices)
    {
        _disposeServices = disposeServices;
    }

    /// <summary>
    /// Creates a fork with <paramref name="createFork"/> and registers it as open, before any
    /// initializer runs. Both happen under this scope's lock, so this scope cannot start ending,
    /// and its container cannot be disposed, between the check and the registration.
    /// Fails once this scope has started ending.
    /// </summary>
    internal OwnedScope AttachFork(Type root, Func<OwnedScope> createFork)
    {
        lock (_lock)
        {
            if (_ending is not null)
            {
                throw new ParentScopeEndedException(root);
            }
            var fork = createFork();
            var state = fork.State;
            state._parent = this;
            state._root = root;
            _openForks.Add(state);
            return fork;
        }
    }

    internal void AddValue(ScopeNode node, object value)
    {
        if (!ImmutableInterlocked.TryAdd(ref _values, node, value))
        {
            throw new ScopeValueAlreadyFilledException(node.Type);
        }
    }

    /// <summary>
    /// Settles a scope that will not be returned, and tells whether its parent, if any, had started
    /// ending by then. The opener first starts ending the scope, so a parent waiting for it joins
    /// that ending and never reports it as a fork left open.
    /// </summary>
    internal bool SettleUnpublished()
    {
        if (_parent is not { } parent)
        {
            return false;
        }
        lock (parent._lock)
        {
            _openSettled.TrySetResult();
            if (parent._ending is null)
            {
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Settles this scope as returned to its opener, unless its parent has started ending.
    /// Checking and settling under the parent's lock means a parent that starts ending either
    /// sees the fork returned, and ends it as left open, or makes this fail.
    /// </summary>
    internal bool TryPublish()
    {
        if (_parent is not { } parent)
        {
            return true;
        }
        lock (parent._lock)
        {
            if (parent._ending is not null)
            {
                return false;
            }
            _openSettled.TrySetResult();
            return true;
        }
    }

    private void RemoveFork(ScopeState fork)
    {
        lock (_lock)
        {
            _openForks.Remove(fork);
        }
    }

    internal ScopeEnding EndAsync()
    {
        TaskCompletionSource<Exception?> ending;
        ScopeState[] forks;
        lock (_lock)
        {
            if (_ending is not null)
            {
                return new(_ending.Task, StartedHere: false);
            }
            ending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _ending = ending;
            forks = [.. _openForks];
        }
        return new(EndAndPublishAsync(forks, ending), StartedHere: true);
    }

    private async Task<Exception?> EndAndPublishAsync(ScopeState[] forks, TaskCompletionSource<Exception?> ending)
    {
        try
        {
            var failure = await RunEndingAsync(forks);
            ending.SetResult(failure);
            return failure;
        }
        catch (Exception unexpected)
        {
            ending.SetException(unexpected);
            throw;
        }
    }

    /// <summary>
    /// Ends forks left open, waiting for any still opening, then disposes the services, then
    /// closes the resources. Every step is attempted; the failures are reported together.
    /// </summary>
    private async Task<Exception?> RunEndingAsync(ScopeState[] forks)
    {
        var failures = new CleanupFailures();
        var leftOpen = new List<Type>();
        try
        {
            foreach (var fork in forks)
            {
                await fork._openSettled.Task;
                // Whoever started a fork's ending reports its failure; joining only waits.
                var ending = fork.EndAsync();
                var forkFailure = await ending.Completion;
                if (!ending.StartedHere)
                {
                    continue;
                }
                leftOpen.Add(fork._root!);
                if (forkFailure is not null)
                {
                    failures.Add(forkFailure);
                }
            }
            if (_disposeServices is not null)
            {
                await _disposeServices(failures);
            }
            await Resources.CloseAsync(failures);
        }
        finally
        {
            _parent?.RemoveFork(this);
        }

        ImmutableArray<Type> forksLeftOpen = [.. leftOpen];
        if (failures.Failures.Count > 0)
        {
            return new ScopeCleanupException(forksLeftOpen, [.. failures.Failures]);
        }
        if (forksLeftOpen.Length > 0)
        {
            return new ForkLeftOpenException(forksLeftOpen);
        }
        return null;
    }

    /// <summary>
    /// The container disposing the scope's services. For a raw scope this starts the ending. Otherwise
    /// it is a step of an ending already running, so waiting for that ending would never finish.
    /// </summary>
    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        var ending = EndAsync();
        if (ending.StartedHere)
        {
            await ending.ThrowIfStartedHereAndFailed();
        }
    }
}
