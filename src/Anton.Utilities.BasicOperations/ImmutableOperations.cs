namespace Anton.Utilities.BasicOperations;

/// <summary>Replaces whole values, and shares them instead of copying.</summary>
public sealed class ImmutableOperations<T> : IMerger<T>, IBasicOperations<T>
{
    private ImmutableOperations()
    {
    }

    public static ImmutableOperations<T> Instance { get; } = new();

    public T Merge(
        T from,
        T? into,
        OperationContext context)
    {
        context.NoteSet(old: into, value: from);
        return from;
    }

    public T? Empty() => default;
    public T Copy(T from) => from;
    public T? Reset(T? item) => default;
}
