namespace Anton.Utilities.DependencyInjection.ScopePlans;

internal static class Disposal
{
    /// <summary>Disposes <paramref name="instance"/> asynchronously if it can be, and does nothing if it is not disposable.</summary>
    public static ValueTask DisposeAsync(object? instance)
    {
        switch (instance)
        {
            case IAsyncDisposable asyncDisposable:
                return asyncDisposable.DisposeAsync();
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
        return ValueTask.CompletedTask;
    }
}
