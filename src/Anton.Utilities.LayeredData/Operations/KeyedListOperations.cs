using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData;

/// <summary>
/// Merges items with equal keys, and appends the rest in their order. When one list repeats a key,
/// its later items merge into the first.
/// </summary>
internal sealed class KeyedListOperations<T>(IServiceProvider services, string registrationMethod)
    : IMerger<List<T>>,
        IBasicOperations<List<T>>
    where T : class
{
    // Resolved on use, because a class can hold a list of itself.
    private IMerger<T> Merger
    {
        get
        {
            return LayeredServices.Merger<T>(
                services: services,
                registrationMethod: registrationMethod);
        }
    }

    private IBasicOperations<T> Operations
    {
        get
        {
            return LayeredServices.Operations<T>(
                services: services,
                registrationMethod: registrationMethod);
        }
    }

    private IKeyEqualityComparer<T> Comparer =>
        services.GetService<IKeyEqualityComparer<T>>() ?? throw new LayeredItemKeyMissingException(typeof(T));

    public List<T> Empty() => [];
    public List<T> Reset(List<T>? item) => [];

    public List<T> Copy(List<T> from)
    {
        var operations = Operations;
        var ret = new List<T>(from.Count);
        foreach (var item in from)
        {
            var checkedItem = NotNull(item);
            ret.Add(operations.Copy(checkedItem));
        }
        return ret;
    }

    public List<T> Merge(List<T> from, List<T>? into)
    {
        into ??= [];
        var merger = Merger;
        var operations = Operations;
        var indices = new Dictionary<T, int>(Comparer);
        for (int i = 0; i < into.Count; i++)
        {
            var item = NotNull(into[i]);
            indices.TryAdd(key: item, value: i);
        }

        foreach (var item in from)
        {
            if (indices.TryGetValue(key: NotNull(item), value: out int index))
            {
                into[index] = merger.Merge(from: item, into: into[index]);
                continue;
            }

            indices.Add(key: item, value: into.Count);
            var copy = operations.Copy(item);
            into.Add(copy);
        }
        return into;
    }

    private static T NotNull(T? item) => item ?? throw new LayeredItemNullException(typeof(T));
}
