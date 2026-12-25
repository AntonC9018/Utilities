using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers;

/// <summary>Also hears which layer and which of its updates makes the changes that follow.</summary>
public interface ILayerNotes : INotes
{
    void Start<T>(LayerData layer, IUpdater<T> updater) where T : class, INodeData<T>;
}
