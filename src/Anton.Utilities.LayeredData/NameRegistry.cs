namespace Anton.Utilities.LayeredData;

public interface ICreateFromString<out T>
{
    static abstract T Create(string value);
}

/// <summary>Hands out names that must not repeat.</summary>
public sealed class NameRegistry<T>
    where T : ICreateFromString<T>
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _registered = [];

    public T Register(string name)
    {
        lock (_lock)
        {
            if (!_registered.Add(name))
            {
                throw new NameAlreadyRegisteredException(typeof(T), name);
            }
        }
        return T.Create(name);
    }
}
