namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Where an operation is and who hears about its changes. The default notes nothing, and then
/// nothing is spent on paths either.
/// </summary>
public readonly struct OperationContext(INotes? notes, PropertyPath? path = null)
{
    public INotes? Notes { get; } = notes;
    public PropertyPath Path => path ?? PropertyPath.Root;

    /// <summary>The context for a value inside the current one.</summary>
    public OperationContext In(PropertyPath relative)
    {
        if (Notes is null)
        {
            return this;
        }
        return new(notes: Notes, path: Path.Append(relative));
    }

    public OperationContext InItem<T>(T item, IEqualityComparer<T> comparer)
    {
        if (Notes is null)
        {
            return this;
        }
        return new(notes: Notes, path: Path.Item(item: item, comparer: comparer));
    }

    public void NoteSet<T>(T? old, T? value)
    {
        Notes?.Set(
            path: Path,
            old: old,
            value: value);
    }

    /// <summary>
    /// Notes a key when it changes. The items of a list have the same key already when they merge.
    /// </summary>
    public void NoteKey<T>(T? old, T? value)
    {
        if (Notes is null || EqualityComparer<T>.Default.Equals(x: old, y: value))
        {
            return;
        }
        NoteSet(old: old, value: value);
    }

    /// <summary>
    /// Notes an object that wasn't there, before its values are set. The object that everything
    /// merges into always gets created, so that says nothing.
    /// </summary>
    public void NoteCreated<T>(T value) where T : class
    {
        bool isInside = Path.Parent is not null;
        if (isInside)
        {
            NoteSet(old: null, value: value);
        }
    }

    public void NoteReset<T>(T? old) => Notes?.Reset(path: Path, old: old);

    /// <summary>The context has to be the one of the list.</summary>
    public void NoteAdded<T>(T item, IEqualityComparer<T> comparer)
    {
        Notes?.Added(path: Path.Item(item: item, comparer: comparer), item: item);
    }

    /// <inheritdoc cref="NoteAdded{T}"/>
    public void NoteRemoved<T>(T item, IEqualityComparer<T> comparer)
    {
        Notes?.Removed(path: Path.Item(item: item, comparer: comparer), item: item);
    }

    public void NoteCleared<T>(IReadOnlyList<T>? old) => Notes?.Cleared(path: Path, old: old);
    public void NoteMerged() => Notes?.Merged(Path);
}
