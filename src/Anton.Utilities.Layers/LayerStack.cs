using System.Collections;
using System.Runtime.InteropServices;

namespace Anton.Utilities.Layers;

/// <summary>A layer in a <see cref="LayerStack"/>.</summary>
public sealed class StackLayer : LayerData;

/// <summary>
/// Layers for an application that doesn't need a tree of them. Each one applies on top of the
/// layers added before it.
/// </summary>
public sealed class LayerStack : IReadOnlyList<StackLayer>
{
    private readonly List<StackLayer> _layers = [];

    public int Count => _layers.Count;
    public StackLayer this[int index] => _layers[index];

    public StackLayer Add(Layer layer)
    {
        var ret = new StackLayer
        {
            Layer = layer,
        };
        _layers.Add(ret);
        return ret;
    }

    public IEnumerator<StackLayer> GetEnumerator() => _layers.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal ReadOnlySpan<StackLayer> AsSpan() => CollectionsMarshal.AsSpan(_layers);
}
