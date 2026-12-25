namespace Anton.Utilities.BasicOperations.Tests;

[GenerateOperations]
public sealed class Course
{
    public string? Title { get; set; }
    public int? Hours { get; set; }
    public Place Place { get; set; } = new();
    public Place? Backup { get; set; }
    public List<string> Tags { get; set; } = [];
    public List<Lesson> Lessons { get; set; } = [];
    public List<ITask>? Tasks { get; set; }
    public int[]? Rooms { get; set; }
    public List<Meeting>? Meetings { get; set; }
    public Meeting? Exam { get; set; }
}

public sealed class Place
{
    public string? City { get; set; }
    public Address? Address { get; set; }
    public List<string> Halls { get; set; } = [];
}

public sealed class Meeting
{
    [Key] public string? Topic { get; set; }
    [Key] public int? Day { get; set; }
}

[GenerateOperations]
public sealed class Folder
{
    [Key] public string? Name { get; set; }
    public List<Folder>? Folders { get; set; }
    [Immutable] public Folder? Parent { get; set; }
}

public sealed class Address
{
    public string? Street { get; set; }
}

public sealed class Lesson
{
    [Key] public required string Name { get; init; }
    public int? Hour { get; set; }
    public List<string> Notes { get; set; } = [];
}

[OpenHierarchy]
public interface ITask;

public sealed class ReadTask : ITask
{
    [Key] public required string Book { get; init; }
    public int? Page { get; set; }
}

public sealed class WriteTask : ITask
{
    [Key] public required string Topic { get; init; }
}
