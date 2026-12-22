namespace Anton.Utilities.DependencyInjection.ScopePlans;

/// <summary>The constructor lists the inputs, so the scope plan can see them.</summary>
public interface IFactory<out T>
{
    T Create();
}

/// <summary>The constructor lists the inputs, so the scope plan can see them.</summary>
public interface IInitializer<T>
    where T : class
{
    ValueTask<T> InitializeAsync(CancellationToken cancellationToken);
}
