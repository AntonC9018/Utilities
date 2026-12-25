namespace Anton.Utilities.BasicOperations.Tests;

public sealed class PropertyTests
{
    private static readonly PropertySet<Course> Properties = CourseOperations.Instance.Properties;

    [Fact]
    public void APropertyReadsAndChangesAnyObject()
    {
        var course = new Course();

        CourseProperties.Hours.Set(owner: course, value: 4);

        Assert.Equal(expected: 4, actual: course.Hours);
        Assert.Equal(expected: 4, actual: CourseProperties.Hours.Get(course));

        CourseProperties.Hours.Reset(course);
        Assert.Null(course.Hours);
    }

    [Fact]
    public void SettingAPropertyCopiesTheValue()
    {
        var course = new Course();
        List<string> tags = ["a"];

        CourseProperties.Tags.Set(owner: course, value: tags);
        tags.Add("b");

        Assert.Equal(expected: ["a"], actual: course.Tags);
    }

    [Fact]
    public void PropertiesOfInnerObjectsAreReachedFromTheOutside()
    {
        var street = CourseProperties.Backup
            .Then(PlaceProperties.Address)
            .Then(AddressProperties.Street);
        var course = new Course();

        Assert.Equal(expected: "Backup.Address.Street", actual: street.Path.ToString());
        Assert.Null(street.Get(course));

        street.Reset(course);
        Assert.Null(course.Backup);

        street.Set(owner: course, value: "Main");
        Assert.Equal(expected: "Main", actual: course.Backup!.Address!.Street);
    }

    [Fact]
    public void ResettingDoesNotCreateTheObjectAroundTheProperty()
    {
        var halls = CourseProperties.Backup.Then(PlaceProperties.Halls);
        var course = new Course();

        halls.Reset(course);
        Assert.Null(course.Backup);

        course.Backup = new()
        {
            Halls = ["A"],
        };
        halls.Reset(course);
        Assert.Empty(course.Backup.Halls);
    }

    [Theory]
    [InlineData("Title", "Title")]
    [InlineData("title", "Title")]
    [InlineData("place.CITY", "Place.City")]
    [InlineData("Backup.Address.Street", "Backup.Address.Street")]
    [InlineData("Place.Nope", null)]
    [InlineData("Title.Nope", null)]
    [InlineData("Lessons.Name", null)]
    [InlineData("", null)]
    public void APropertyIsFoundByItsPath(string path, string? expected)
    {
        var property = Properties.Find(path: path, comparison: StringComparison.OrdinalIgnoreCase);

        Assert.Equal(expected: expected, actual: property?.Path.ToString());
    }

    [Fact]
    public void AVisitorGetsTheTypeOfTheValue()
    {
        var visitor = new KindVisitor();

        var kinds = Properties.Select(x => x.Accept(visitor));

        Assert.Equal(
            expected:
            [
                "String",
                "Nullable`1",
                "Place",
                "Place",
                "list of String",
                "list of Lesson",
                "list of ITask",
                "Int32[]",
                "list of Meeting",
                "Meeting",
            ],
            actual: kinds);
    }

    [Fact]
    public void PathsToTheSameItemAreEqual()
    {
        var lessons = CourseProperties.Lessons.Path;
        var comparer = LessonOperations.Instance;
        var first = lessons
            .Item(item: Lesson(name: "x", hour: 1), comparer: comparer)
            .Property("Hour");
        var second = lessons
            .Item(item: Lesson(name: "x", hour: 2), comparer: comparer)
            .Property("Hour");
        var other = lessons
            .Item(item: Lesson(name: "y", hour: 1), comparer: comparer)
            .Property("Hour");

        Assert.Equal(expected: first, actual: second);
        Assert.Equal(expected: first.GetHashCode(), actual: second.GetHashCode());
        Assert.NotEqual(expected: first, actual: other);
        Assert.True(first.StartsWith(lessons));
        Assert.False(lessons.StartsWith(first));
    }

    [Fact]
    public void WhatIsNeverNullCannotBeSetToNull()
    {
        var course = new Course();

        Assert.Throws<PropertyNotNullableException>(() => CourseProperties.Tags.Set(owner: course, value: null));
        Assert.Throws<PropertyNotNullableException>(() => CourseProperties.Place.Set(owner: course, value: null));
        CourseProperties.Tasks.Set(owner: course, value: null);
        CourseProperties.Backup.Set(owner: course, value: null);
    }

    [Fact]
    public void RemovingLooksAtEveryItem()
    {
        var course = new Course
        {
            Tags = ["a", "b", "a"],
        };

        Assert.True(CourseProperties.Tags.Remove(owner: course, item: "a"));
        Assert.False(CourseProperties.Tags.Remove(owner: course, item: "a"));
        Assert.Equal(expected: ["b"], actual: course.Tags);
    }

    [Fact]
    public void APathKeepsTheKeyThatTheItemHad()
    {
        var meeting = new Meeting
        {
            Topic = "exam",
            Day = 5,
        };
        var path = CourseProperties.Meetings.Path.Item(item: meeting, comparer: MeetingOperations.Instance);
        var same = CourseProperties.Meetings.Path.Item(item: meeting, comparer: MeetingOperations.Instance);

        meeting.Day = 6;
        var moved = CourseProperties.Meetings.Path.Item(item: meeting, comparer: MeetingOperations.Instance);

        Assert.Equal(expected: "Meetings[exam, 5]", actual: path.ToString());
        Assert.Equal(expected: same, actual: path);
        Assert.NotEqual(expected: moved, actual: path);
    }

    [Fact]
    public void AKeyCannotBeReset()
    {
        var lesson = Lesson(name: "x", hour: 1);

        Assert.False(LessonProperties.Name.CanReset);
        Assert.Throws<PropertyNotResettableException>(() => LessonProperties.Name.Reset(lesson));
    }

    private static Lesson Lesson(string name, int hour)
    {
        return new()
        {
            Name = name,
            Hour = hour,
        };
    }

    private sealed class KindVisitor : IPropertyVisitor<Course, string>
    {
        public string Visit<TValue>(Property<Course, TValue> property) => typeof(TValue).Name;
        public string VisitList<TItem>(ListProperty<Course, TItem> property) => $"list of {typeof(TItem).Name}";
    }
}
