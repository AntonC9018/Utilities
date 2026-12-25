using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>
/// Remembers only which layer changed each property last, which is where its value came from.
/// </summary>
public sealed class LastLayers : ILayerNotes
{
    private sealed class Entry
    {
        /// <summary>The last change of the value or of something inside it.</summary>
        public Change Touched;

        /// <summary>The last change of the whole value, which everything inside it came with.</summary>
        public Change Replaced;
    }

    /// <param name="Order">Later changes have greater numbers. Zero when there is none.</param>
    private readonly record struct Change(int Order, LayerData? Layer);

    private readonly Dictionary<PropertyPath, Entry> _entries = [];
    private readonly SingleConfig _config = new();
    private LayerData? _layer;
    private int _order;

    /// <summary>
    /// The layer that changed the property last, or something inside it, or the object that it is
    /// inside of. Null when no layer did.
    /// </summary>
    public LayerData? Of(PropertyPath path)
    {
        var ret = default(Change);
        if (_entries.TryGetValue(key: path, value: out var own))
        {
            ret = own.Touched;
        }

        for (var outer = path.Parent; outer is not null; outer = outer.Parent)
        {
            if (!_entries.TryGetValue(key: outer, value: out var entry))
            {
                continue;
            }

            if (entry.Replaced.Order > ret.Order)
            {
                ret = entry.Replaced;
            }
        }
        return ret.Layer;
    }

    /// <inheritdoc cref="Of(PropertyPath)"/>
    public LayerData? Of<T>(Property<T> property) where T : class => Of(property.Path);

    void ILayerNotes.Start<T>(LayerData layer, IUpdater<T> updater)
    {
        _config.Check(typeof(T));
        _layer = layer;
    }

    void INotes.Set<T>(
        PropertyPath path,
        T? old,
        T? value)
        where T : default
    {
        Replace(path);
    }

    void INotes.Reset<T>(PropertyPath path, T? old) where T : default => Replace(path);
    void INotes.Added<T>(PropertyPath path, T item) => Replace(path);
    void INotes.Removed<T>(PropertyPath path, T item) => Replace(path);
    void INotes.Cleared<T>(PropertyPath path, IReadOnlyList<T>? old) => Replace(path);
    void INotes.Merged(PropertyPath path) => Replace(path);

    private void Replace(PropertyPath path)
    {
        _order++;
        var change = new Change(Order: _order, Layer: _layer);
        EntryOf(path).Replaced = change;
        for (var current = path; current is not null; current = current.Parent)
        {
            EntryOf(current).Touched = change;
        }
    }

    private Entry EntryOf(PropertyPath path)
    {
        if (!_entries.TryGetValue(key: path, value: out var ret))
        {
            ret = new();
            _entries.Add(key: path, value: ret);
        }
        return ret;
    }
}
