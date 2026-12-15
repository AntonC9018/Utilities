namespace Anton.Utilities.DependencyInjection.ScopePlans;

public sealed class ScopeInputs
{
    internal ScopeInputs()
    {
    }

    internal Dictionary<ScopeNode, object> Seeds { get; } = [];

    public ScopeInputs Add<T>(T value)
        where T : class
    {
        return Add(ScopeNode.Unkeyed(typeof(T)), value);
    }

    public ScopeInputs AddKeyed<T>(object key, T value)
        where T : class
    {
        return Add(new(typeof(T), key), value);
    }

    private ScopeInputs Add(ScopeNode node, object value)
    {
        ScopeValueGuard.RejectDisposable(node, value);
        Seeds[node] = value;
        return this;
    }
}
