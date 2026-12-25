using System.ComponentModel.DataAnnotations;
using Anton.Utilities.BasicOperations;
using Anton.Utilities.Building;
using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Wrappers;
using KeyAttribute = Anton.Utilities.BasicOperations.KeyAttribute;

namespace Anton.Utilities.Layers.Tests.Sample;

public enum LessonType
{
    Lecture,
    Lab,
}

[Wrapper(OptionalType = typeof(OptionalPercent), NullSentinelMember = nameof(NoPercent))]
public readonly partial record struct Percent(int Value)
{
    internal const int NoPercent = -1;
}

public readonly partial record struct OptionalPercent;

/// <summary>Uses every kind of property.</summary>
[LayeredData]
public sealed partial class RegistryConfig
{
    public const int DefaultDistance = 2;

    [Optional] public bool? SkipAttendance { get; set; }

    [Default(DefaultDistance)] public int? MaxDistance { get; set; }
    [DefaultMethod(nameof(DefaultDelay))] public TimeSpan? Delay { get; set; }

    [StringLength(10)] public string? Name { get; set; }

    [Default(50)] [Range(minimum: 0, maximum: 100)] public OptionalPercent Threshold { get; set; } = OptionalPercent.Null;
    [Optional] public OptionalPercent Bonus { get; set; } = OptionalPercent.Null;

    public CredentialsSource? Credentials { get; set; }
    [Optional] public Limits? Limits { get; set; }

    public List<string> Tags { get; set; } = [];
    [Optional] public List<int>? Columns { get; set; }
    public Dictionary<string, int> Marks { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string[] Files { get; set; } = [];

    public List<GroupRule> Groups { get; set; } = [];
    public List<ITaskSource> Sources { get; set; } = [];

    [MergeMethod(nameof(MergeDates))]
    [Optional]
    public List<DateOnly>? Dates { get; set; }

    public Appearance Appearance { get; set; } = new();

    internal static TimeSpan DefaultDelay() => TimeSpan.FromSeconds(0.5);

    internal static List<DateOnly>? MergeDates(List<DateOnly> from, List<DateOnly>? into)
    {
        return [.. into ?? [], .. from];
    }

    [Validate]
    internal static IEnumerable<string> Validate(BuiltRegistryConfig built)
    {
        if (built.Delay < TimeSpan.Zero)
        {
            yield return "The delay is negative.";
        }
    }
}

/// <summary>A list item with a key of two properties.</summary>
[Built]
public sealed class GroupRule
{
    [Key] public required string Faculty { get; init; }
    [Key] public int? SubGroup { get; init; }
    public string? Teacher { get; set; }
    [Default(LessonType.Lab)] public LessonType? Type { get; set; }
}

/// <summary>A nested part that only looks different when it is set.</summary>
public sealed class Appearance
{
    public string? Color { get; private set; }
    public float? Width { get; set; }

    public void Paint(string color) => Color = color;
}
