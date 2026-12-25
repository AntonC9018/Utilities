using Anton.Utilities.BasicOperations;
using Anton.Utilities.Trees;

namespace Anton.Utilities.Layers;

/// <summary>
/// Applies what every layer does to a config, starting with the first. Returns null when no layer
/// has the config, or the last one that touches it removes it.
/// </summary>
/// <remarks>
/// The services are for updates that ask for them. The notes hear about every change as it is made,
/// and nothing is noted without them.
/// </remarks>
public static class LayerConstruction
{
    extension(NodePath<MutableNode> path)
    {
        /// <inheritdoc cref="LayerConstruction"/>
        public T? ConstructValue<T>(IServiceProvider? services = null, INotes? notes = null)
            where T : class, INodeData<T>
        {
            return Construct<T, MutableNode>(
                layers: path.Nodes.AsSpan(),
                services: services,
                notes: notes);
        }

        /// <inheritdoc cref="LayerConstruction"/>
        /// <param name="key">Only says which config to construct.</param>
        public T? ConstructValue<T>(
            NodeDataKey<T> key,
            IServiceProvider? services = null,
            INotes? notes = null)
            where T : class, INodeData<T>
        {
            _ = key;
            return path.ConstructValue<T>(services: services, notes: notes);
        }
    }

    extension(LayerStack stack)
    {
        /// <inheritdoc cref="LayerConstruction"/>
        public T? ConstructValue<T>(IServiceProvider? services = null, INotes? notes = null)
            where T : class, INodeData<T>
        {
            return Construct<T, StackLayer>(
                layers: stack.AsSpan(),
                services: services,
                notes: notes);
        }
    }

    private static T? Construct<T, TLayer>(
        ReadOnlySpan<TLayer> layers,
        IServiceProvider? services,
        INotes? notes)
        where T : class, INodeData<T>
        where TLayer : LayerData
    {
        var context = new UpdateContext(operation: new(notes), services: services);
        var layerNotes = notes as ILayerNotes;
        T? current = null;
        foreach (var layer in layers)
        {
            if (layer.Get<T>() is not { IsEmpty: false } config)
            {
                continue;
            }

            current ??= T.Operations.Empty() ?? throw new EmptyValueMissingException(typeof(T));
            foreach (var updater in config.UpdateActions)
            {
                layerNotes?.Start(layer: layer, updater: updater);
                current = updater.Update(value: current, context: context);
                if (current is null)
                {
                    // The layer removed the config, so there is nothing left for it to change.
                    break;
                }
            }
        }
        return current;
    }
}
