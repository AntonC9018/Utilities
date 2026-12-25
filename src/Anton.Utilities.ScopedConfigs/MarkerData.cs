using Anton.Utilities.Layers;
using Anton.Utilities.Trees;

namespace Anton.Utilities.ScopedConfigs;

// Type-erased marker config.
// Should be cast in GetCurrentPath.
public readonly record struct MarkerData(object Value);

public interface IMarkerDataHelper
{
    MarkerData GetMarkerData(IServiceProvider sp);
    NodePath<MutableNode>? GetCurrentPath(MarkerData data);
}

public abstract class MarkerDataHelperBase<T> : IMarkerDataHelper
    where T : class, INodeData<T>
{
    MarkerData IMarkerDataHelper.GetMarkerData(IServiceProvider sp)
    {
        var c = GetMarkerData(sp);
        return new(c);
    }

    NodePath<MutableNode>? IMarkerDataHelper.GetCurrentPath(MarkerData data)
    {
        if (data.Value is not T c)
        {
            Type? actualType = null;
            if (data.Value is not null)
            {
                actualType = data.Value.GetType();
            }

            throw new MarkerConfigTypeMismatchException(
                expectedType: typeof(T),
                actualType: actualType);
        }
        var ret = GetCurrentPath(c);
        return ret;
    }

    public abstract T GetMarkerData(IServiceProvider sp);
    public abstract NodePath<MutableNode>? GetCurrentPath(T marker);
}
