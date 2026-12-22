using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Opens planned scopes: forks of <paramref name="parent"/>, or scopes of their own without one.</summary>
internal sealed class PlannedScopeOpener<THandler>(
    ScopePlan<THandler> plan,
    ScopePlanGraph graph,
    IServiceScopeFactory scopes,
    ScopeState? parent)
    where THandler : notnull
{
    public async ValueTask<PlannedScope<THandler>> OpenAsync(
        Action<ScopeInputs>? inputs,
        CancellationToken cancellationToken)
    {
        var scope = CreateScope();
        Exception? openFailure = null;
        try
        {
            var parentValues = parent?.Values ?? ImmutableDictionary<ScopeNode, object>.Empty;
            var seeds = CheckSeeds(inputs, parentValues);
            await FillAsync(scope, seeds, parentValues, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var handler = scope.GetOrActivate<THandler>();
            if (scope.State.TryPublish())
            {
                return new(scope, handler);
            }
        }
        catch (Exception failure)
        {
            openFailure = failure;
        }

        var reported = await EndUnpublishedAsync(scope.State, openFailure);
        if (ReferenceEquals(objA: reported, objB: openFailure))
        {
            ExceptionDispatchInfo.Throw(reported);
        }
        throw reported;
    }

    private OwnedScope CreateScope()
    {
        if (parent is null)
        {
            return OwnedScope.Create(scopes);
        }
        return parent.AttachFork(typeof(THandler), () => OwnedScope.Create(scopes));
    }

    /// <summary>Returns the supplied seeds, after checking them together with the inherited ones.</summary>
    private Dictionary<ScopeNode, object> CheckSeeds(
        Action<ScopeInputs>? inputs,
        ImmutableDictionary<ScopeNode, object> parentValues)
    {
        var scopePlan = plan.Plan;
        if (scopePlan.Errors.Length > 0)
        {
            throw new ScopePlanErrorsException(scopePlan.Root, scopePlan.Errors);
        }
        var supplied = new ScopeInputs();
        parent?.SharedInputs?.Invoke(supplied);
        inputs?.Invoke(supplied);
        ImmutableArray<ScopeNode> unregistered =
        [
            .. supplied.Seeds.Keys
                .Concat(supplied.LazySeeds.Keys)
                .Where(n => !graph.Values.IsSeed(n) && !graph.Values.IsFixedSeed(n)),
        ];
        if (unregistered.Length > 0)
        {
            throw new UnregisteredSeedsException(scopePlan.Root, unregistered);
        }
        supplied.CreateLazySeeds(n => !graph.Values.IsFixedSeed(n) && graph.MayNeedSeed(scopePlan.Root, n));
        var seeds = supplied.Seeds
            .Where(s => !graph.Values.IsFixedSeed(s.Key))
            .ToDictionary();
        ImmutableArray<ScopeNode> missing =
        [
            .. scopePlan.Seeds.Where(n => !seeds.ContainsKey(n) && !parentValues.ContainsKey(n)),
        ];
        if (missing.Length > 0)
        {
            throw new MissingSeedsException(scopePlan.Root, missing);
        }
        return seeds;
    }

    /// <summary>
    /// Ends a scope that is never returned to the caller, then lets a waiting parent continue.
    /// Returns what to report: that the parent ended, when it started ending before the scope
    /// settled, and <paramref name="openFailure"/>; paired with any failure to end the scope as a
    /// <see cref="CleanupAfterFailureException"/>.
    /// </summary>
    private static async ValueTask<Exception> EndUnpublishedAsync(ScopeState state, Exception? openFailure)
    {
        var ending = state.EndAsync();
        Debug.Assert(ending.StartedHere, "Nothing else ends a scope before it is returned or settled.");
        bool parentEnded = state.SettleUnpublished();
        Debug.Assert(parentEnded || openFailure is not null, "A fork is only rejected by a parent that is ending.");
        var cleanupFailure = await ending.Completion;

        var failures = new List<Exception>();
        if (parentEnded)
        {
            failures.Add(new ParentScopeEndedException(typeof(THandler)));
        }
        if (openFailure is not null)
        {
            failures.Add(openFailure);
        }
        Exception failure = failures is [var only] ? only : new AggregateException(failures);
        if (cleanupFailure is null)
        {
            return failure;
        }
        return CleanupAfterFailureException.Create(failure, [cleanupFailure]);
    }

    private async ValueTask FillAsync(
        OwnedScope scope,
        Dictionary<ScopeNode, object> seeds,
        ImmutableDictionary<ScopeNode, object> parentValues,
        CancellationToken cancellationToken)
    {
        foreach (var (node, value) in Inherited(seeds, parentValues))
        {
            Fill(scope, node, value);
        }
        foreach (var (node, value) in seeds)
        {
            Fill(scope, node, value);
        }
        foreach (var step in plan.Plan.Steps)
        {
            var node = ScopeNode.Unkeyed(step.Value);
            if (scope.State.Values.ContainsKey(node))
            {
                continue;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var initializer = (IInitializer) scope.Services.GetRequiredService(step.Initializer);
            var value = await initializer.InitializeUntypedAsync(cancellationToken);
            ScopeValueGuard.CheckProduced(node, value, step.Initializer);
            Fill(scope, node, value);
        }
    }

    // Values the fork's own plan does not need are carried too, for grandchildren.
    private IEnumerable<KeyValuePair<ScopeNode, object>> Inherited(
        Dictionary<ScopeNode, object> seeds,
        ImmutableDictionary<ScopeNode, object> parentValues)
    {
        var replaced = seeds.Keys.Where(parentValues.ContainsKey).ToHashSet();
        return parentValues.Where(entry => CanInherit(entry.Key, replaced));
    }

    private bool CanInherit(ScopeNode node, HashSet<ScopeNode> replacedSeeds)
    {
        if (graph.Values.IsSeed(node))
        {
            if (replacedSeeds.Contains(node))
            {
                return false;
            }
            return true;
        }
        var closure = graph.GetNode(node).Closure;
        // It may have been built from any of the replaced seeds.
        if (closure.IsOpaque && replacedSeeds.Count > 0)
        {
            return false;
        }
        if (closure.Seeds.Any(replacedSeeds.Contains))
        {
            return false;
        }
        return true;
    }

    private void Fill(OwnedScope scope, ScopeNode node, object value)
    {
        var services = scope.Services;
        var slotType = graph.Values.SlotTypeOf(node);
        var slot = node.Key is null
            ? services.GetRequiredService(slotType)
            : services.GetRequiredKeyedService(slotType, node.Key);
        ((ISlot) slot).Fill(value);
        scope.State.AddValue(node, value);
    }
}
