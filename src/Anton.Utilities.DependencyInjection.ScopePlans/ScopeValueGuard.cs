namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>Checks that the compiler cannot make: values arrive as objects, or from code without nullable checks.</summary>
internal static class ScopeValueGuard
{
    /// <summary>Checks what a factory or initializer returned.</summary>
    public static void CheckProduced(ScopeNode node, object? value, Type producer)
    {
        if (value is null)
        {
            throw new NullScopeValueException(node, producer);
        }
        RejectDisposable(node, value);
    }

    public static void CheckSupplied(ScopeNode seed, object? value)
    {
        if (value is null)
        {
            throw new NullSeedException(seed);
        }
        RejectDisposable(seed, value);
    }

    public static void RejectDisposable(ScopeNode node, object value)
    {
        if (value is IDisposable or IAsyncDisposable)
        {
            throw new DisposableScopeValueException(node);
        }
    }
}
