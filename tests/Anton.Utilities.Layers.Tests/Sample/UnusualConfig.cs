using System.Collections.Immutable;
using System.Drawing;
using Anton.Utilities.BasicOperations;
using Anton.Utilities.Building;
using Anton.Utilities.Layers.Tests.Parts;

namespace Anton.Utilities.Layers.Tests.Sample;

/// <summary>Has the properties that are easy to merge, copy or save wrongly.</summary>
[LayeredData]
public sealed partial class UnusualConfig
{
    [Optional] public required string Owner { get; set; }
    [Optional] public List<GroupRule>? Rules { get; set; }
    public List<List<int>> Rows { get; set; } = [];
    [Optional] public Route? Route { get; set; }
    [Optional] public Color? Background { get; set; }
    public ImmutableArray<int> Codes { get; set; }
    [Optional] public Address? Address { get; set; }
    [Optional] public Period? Period { get; set; }
}

/// <summary>A part whose values all come from the constructor.</summary>
public sealed record Address(string? City, string? Street, int? Floor = 1);

/// <summary>Replaced whole.</summary>
[Immutable]
public sealed record Period(int First, int? Last, Direction Direction = Direction.Back);

public enum Direction
{
    Back = -1,
    Forward = 1,
}
