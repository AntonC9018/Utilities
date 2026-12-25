using System.Collections;
using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

public enum LayerChangeKind
{
    Set,
    Reset,
    Added,
    Removed,
    Cleared,

    /// <summary>Handwritten code that doesn't say what it changed.</summary>
    Merged,
}

/// <summary>One thing that a layer did to a config.</summary>
/// <param name="Updater">The <see cref="IUpdater{T}"/> that did it.</param>
public readonly record struct LayerChange(
    LayerData Layer,
    object Updater,
    LayerChangeKind Kind,
    PropertyPath Path);

/// <summary>
/// Everything that the layers did, in order. Keeps where each change was made, but not the values.
/// </summary>
public sealed class LayerHistory : ILayerNotes, IReadOnlyList<LayerChange>
{
    private readonly List<LayerChange> _changes = [];
    private readonly SingleConfig _config = new();
    private LayerData? _layer;
    private object? _updater;

    public int Count => _changes.Count;
    public LayerChange this[int index] => _changes[index];

    /// <summary>The changes of the property or something inside it, and of what it is inside of.</summary>
    public IEnumerable<LayerChange> Of(PropertyPath path)
    {
        foreach (var change in _changes)
        {
            if (change.Path.StartsWith(path) || path.StartsWith(change.Path))
            {
                yield return change;
            }
        }
    }

    public IEnumerator<LayerChange> GetEnumerator() => _changes.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    void ILayerNotes.Start<T>(LayerData layer, IUpdater<T> updater)
    {
        _config.Check(typeof(T));
        _layer = layer;
        _updater = updater;
    }

    void INotes.Set<T>(
        PropertyPath path,
        T? old,
        T? value)
        where T : default
    {
        Add(kind: LayerChangeKind.Set, path: path);
    }

    void INotes.Reset<T>(PropertyPath path, T? old) where T : default => Add(kind: LayerChangeKind.Reset, path: path);
    void INotes.Added<T>(PropertyPath path, T item) => Add(kind: LayerChangeKind.Added, path: path);
    void INotes.Removed<T>(PropertyPath path, T item) => Add(kind: LayerChangeKind.Removed, path: path);
    void INotes.Cleared<T>(PropertyPath path, IReadOnlyList<T>? old) => Add(kind: LayerChangeKind.Cleared, path: path);
    void INotes.Merged(PropertyPath path) => Add(kind: LayerChangeKind.Merged, path: path);

    private void Add(LayerChangeKind kind, PropertyPath path)
    {
        if (_layer is null || _updater is null)
        {
            throw new InvalidOperationException("The notes only follow a config while its layers are applied.");
        }

        _changes.Add(new(
            Layer: _layer,
            Updater: _updater,
            Kind: kind,
            Path: path));
    }
}
