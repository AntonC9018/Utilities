namespace Anton.Utilities.LayeredData.Tests.Parts;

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
[LayeredPart]
public sealed class Limits
{
    public int? MaxRows { get; set; }
    public TimeSpan? Delay { get; set; }
}

[LayeredData]
public sealed partial class SharedConfig
{
    public string? Title { get; set; }
}
