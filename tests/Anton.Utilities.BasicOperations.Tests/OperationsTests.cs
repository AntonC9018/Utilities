namespace Anton.Utilities.BasicOperations.Tests;

public sealed class OperationsTests
{
    private static readonly CourseOperations Operations = CourseOperations.Instance;

    [Fact]
    public void MergingKeepsWhatTheNewerObjectLeavesUnset()
    {
        var into = new Course
        {
            Title = "Algebra",
            Hours = 10,
        };
        var from = new Course
        {
            Hours = 20,
        };

        var merged = Operations.Merge(from: from, into: into);

        Assert.Same(expected: into, actual: merged);
        Assert.Equal(expected: "Algebra", actual: merged.Title);
        Assert.Equal(expected: 20, actual: merged.Hours);
    }

    [Fact]
    public void ACopySharesNothingThatCanChange()
    {
        var original = new Course
        {
            Tags = ["a"],
            Lessons = [Lesson(name: "x", hour: 1)],
            Rooms = [1, 2],
        };
        original.Place.City = "Chisinau";

        var copy = Operations.Copy(original);
        copy.Tags.Add("b");
        copy.Lessons[0].Hour = 2;
        copy.Rooms![0] = 5;
        copy.Place.City = "Balti";

        Assert.Equal(expected: ["a"], actual: original.Tags);
        Assert.Equal(expected: 1, actual: original.Lessons[0].Hour);
        Assert.Equal(expected: [1, 2], actual: original.Rooms);
        Assert.Equal(expected: "Chisinau", actual: original.Place.City);
    }

    [Fact]
    public void ACopyMergesRepeatedKeysLikeMergingDoes()
    {
        var from = new Course
        {
            Lessons = [Lesson(name: "x", hour: 1), Lesson(name: "x", hour: 2)],
        };

        var copied = Operations.Copy(from);
        var merged = Operations.Merge(from: from, into: null);

        var copiedLesson = Assert.Single(copied.Lessons);
        var mergedLesson = Assert.Single(merged.Lessons);
        Assert.Equal(expected: 2, actual: copiedLesson.Hour);
        Assert.Equal(expected: 2, actual: mergedLesson.Hour);
        Assert.Equal(expected: 1, actual: from.Lessons[0].Hour);
    }

    [Fact]
    public void ResettingLeavesTheObjectAsNew()
    {
        var course = new Course
        {
            Title = "Algebra",
            Tags = ["a"],
            Backup = new(),
        };

        var ret = Operations.Reset(course);

        Assert.Same(expected: course, actual: ret);
        Assert.Null(course.Title);
        Assert.Empty(course.Tags);
        Assert.Null(course.Backup);
    }

    [Fact]
    public void ItemsAreFoundByTheirKeysAlone()
    {
        IKeyEqualityComparer<Lesson> comparer = LessonOperations.Instance;

        var lesson = Lesson(name: "x", hour: 1);
        var sameLesson = Lesson(name: "x", hour: 2);

        bool areEqual = comparer.Equals(lesson, sameLesson);
        var key = comparer.KeyOf(lesson);

        Assert.True(areEqual);
        Assert.Equal(expected: "x", actual: key.ToString());
    }

    [Fact]
    public void AListOfObjectsMergesWithoutAnOwner()
    {
        List<Lesson> into = [Lesson(name: "x", hour: 1)];
        List<Lesson> from = [Lesson(name: "x", hour: 2), Lesson(name: "y", hour: 3)];

        var merged = LessonOperations.List.Merge(from: from, into: into);

        Assert.Equal(expected: ["x", "y"], actual: merged.Select(x => x.Name));
        Assert.Equal(expected: [2, 3], actual: merged.Select(x => x.Hour));
    }

    [Fact]
    public void ValuesOfAHierarchyMergeOnlyWithTheirOwnType()
    {
        ITask into = Read(book: "b", page: 1);

        var other = ITaskOperations.Instance.Merge(from: Write("t"), into: into);
        var same = ITaskOperations.Instance.Merge(from: Read(book: "b", page: 2), into: into);

        Assert.IsType<WriteTask>(other);
        Assert.Same(expected: into, actual: same);
    }

    private static Lesson Lesson(string name, int hour)
    {
        return new()
        {
            Name = name,
            Hour = hour,
        };
    }

    private static ReadTask Read(string book, int page)
    {
        return new()
        {
            Book = book,
            Page = page,
        };
    }

    private static WriteTask Write(string topic)
    {
        return new()
        {
            Topic = topic,
        };
    }
}
