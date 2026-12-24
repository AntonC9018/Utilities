using System.Diagnostics.CodeAnalysis;

namespace Anton.Utilities.LayeredData;

/// <summary>Replaces whole values, and shares them instead of copying.</summary>
[SuppressMessage(
    category: "Performance",
    checkId: "CA1812",
    Justification = "Created by the registration helpers.")]
internal sealed class ImmutableOperations<T> : IMerger<T>, IBasicOperations<T>
{
    public T Merge(T from, T? into) => from;
    public T? Empty() => default;
    public T Copy(T from) => from;
    public T? Reset(T? item) => default;
}
