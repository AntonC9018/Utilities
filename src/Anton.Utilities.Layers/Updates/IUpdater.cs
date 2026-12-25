namespace Anton.Utilities.Layers;

/// <summary>
/// Changes a config when its value is constructed. The result can only depend on the arguments, and
/// the update should note what it changes.
/// </summary>
public interface IUpdater<T> where T : class, INodeData<T>
{
    /// <summary>May change the value and return it. Null removes the config.</summary>
    T? Update(T value, UpdateContext context);
}
