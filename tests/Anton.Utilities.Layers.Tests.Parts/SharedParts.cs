using System.Diagnostics.CodeAnalysis;
using Anton.Utilities.BasicOperations;

namespace Anton.Utilities.Layers.Tests.Parts;

/// <summary>Where a config takes its login from. Replaced whole.</summary>
[OpenHierarchy]
[Immutable]
public abstract class CredentialsSource;

public sealed class ConfigCredentialsSource : CredentialsSource;

public sealed class ValueCredentialsSource : CredentialsSource
{
    public required Credentials Value { get; init; }
}

public sealed record Credentials(string Login, string Password);

/// <summary>A source of tasks. Sources of the same type with the same path merge.</summary>
[OpenHierarchy]
public interface ITaskSource;

public sealed class FileTaskSource : ITaskSource
{
    [Key] public required string Path { get; set; }
    public string? Sheet { get; set; }
    public int? FirstRow { get; set; }
}

/// <summary>A part that configs of other projects use.</summary>
[GenerateOperations]
public sealed class Limits
{
    public int? MaxRows { get; set; }
    public TimeSpan? Delay { get; set; }
}

[LayeredData]
public sealed partial class SharedConfig
{
    public string? Title { get; set; }
    public Frame? Frame { get; set; }
}

/// <summary>Another project derives from it, which this one can't know.</summary>
[SuppressMessage(category: "Design", checkId: "CR1400", Justification = "A test derives from it.")]
public class Frame
{
    public int? Width { get; set; }
}

/// <summary>Grows with every layer instead of being replaced.</summary>
public sealed class Route
{
    public List<string> Stops { get; init; } = [];
}

public sealed class RouteMerger : IMerger<Route>, IBasicOperations<Route>
{
    public Route Merge(Route from, Route? into, OperationContext context)
    {
        into ??= new();
        into.Stops.AddRange(from.Stops);
        return into;
    }

    public Route Empty() => new();

    public Route Copy(Route from)
    {
        return new()
        {
            Stops = [.. from.Stops],
        };
    }

    public Route Reset(Route? item) => new();
}
