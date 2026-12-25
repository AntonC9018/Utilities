using Anton.Utilities.BasicOperations;
using Anton.Utilities.Building;

namespace Anton.Utilities.Layers.Tests.Sample;

/// <summary>Replaces generated parts with methods of its own.</summary>
[LayeredData(Key = "Counting")]
public sealed partial class CountingConfig
{
    public int Count { get; private set; }
    public int Merges { get; set; }

    public CountingConfig Add(int count)
    {
        Count += count;
        return this;
    }
}

/// <summary>Knows its config better than the generator does.</summary>
public sealed class CountingOperations : IMerger<CountingConfig>, IBasicOperations<CountingConfig>
{
    public CountingConfig Merge(CountingConfig from, CountingConfig? into, OperationContext context)
    {
        into ??= new();
        into.Add(from.Count);
        into.Merges++;
        return into;
    }

    public CountingConfig Empty() => new();
    public CountingConfig Copy(CountingConfig from) => new CountingConfig().Add(from.Count);
    public CountingConfig Reset(CountingConfig? item) => new();
}

/// <summary>A built class that has little in common with its config.</summary>
public sealed partial class CountReport
{
    public required string Text { get; init; }
}

public sealed class CountReportMapper : IDataMapper<CountingConfig, CountReport>
{
    public CountReport Map(CountingConfig input)
    {
        return new()
        {
            Text = $"{input.Count} from {input.Merges} layers",
        };
    }
}
