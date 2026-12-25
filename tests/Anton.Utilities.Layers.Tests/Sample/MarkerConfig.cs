using Anton.Utilities.Building;

namespace Anton.Utilities.Layers.Tests.Sample;

/// <summary>Names the layer that the current scope works with.</summary>
[LayeredData]
public sealed partial class MarkerConfig
{
    [Optional] public string? LayerName { get; init; }
}
