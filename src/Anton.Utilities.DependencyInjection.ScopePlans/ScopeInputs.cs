namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>The seeds supplied to a scope that is opening. Adding one again replaces it.</summary>
public sealed class ScopeInputs
{
    internal ScopeInputs()
    {
    }

    internal Dictionary<ScopeNode, object> Seeds { get; } = [];

    internal Dictionary<ScopeNode, Func<object>> LazySeeds { get; } = [];

    internal bool Contains(ScopeNode node)
    {
        if (Seeds.ContainsKey(node) || LazySeeds.ContainsKey(node))
        {
            return true;
        }
        return false;
    }

    public ScopeInputs Add<T>(T value)
        where T : class
    {
        return Add(ScopeNode.Unkeyed(typeof(T)), value);
    }

    /// <summary>
    /// Supplies a seed that is created only if the handler, or something it can open forks for, may
    /// need it; for inputs shared by several handlers. When a plan has warnings it cannot tell, so the
    /// seed is created. What is resolved by hand from <see cref="PlannedScope{THandler}.Services"/>
    /// does not count as a need.
    /// </summary>
    public ScopeInputs AddLazy<T>(Func<T> create)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(create);
        var node = ScopeNode.Unkeyed(typeof(T));
        Seeds.Remove(node);
        LazySeeds[node] = create;
        return this;
    }

    public ScopeInputs AddKeyed<T>(object key, T value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(key);
        return Add(new(typeof(T), key), value);
    }

    private ScopeInputs Add(ScopeNode node, object value)
    {
        ScopeValueGuard.CheckSupplied(node, value);
        LazySeeds.Remove(node);
        Seeds[node] = value;
        return this;
    }

    /// <summary>Creates the lazy seeds that <paramref name="isNeeded"/> selects, and drops the others.</summary>
    internal void CreateLazySeeds(Func<ScopeNode, bool> isNeeded)
    {
        foreach (var (node, create) in LazySeeds.Where(s => isNeeded(s.Key)).ToList())
        {
            Add(node, create());
        }
        LazySeeds.Clear();
    }
}
