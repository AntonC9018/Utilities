namespace Anton.Utilities.BasicOperations.Tests;

public sealed class NoteTests
{
    private readonly RecordedNotes _notes = new();

    [Fact]
    public void MergingNotesWhatChanged()
    {
        var into = new Course
        {
            Title = "Algebra",
            Lessons = [Lesson("x")],
        };
        var changed = Lesson("x");
        changed.Hour = 9;
        var from = new Course
        {
            Title = "Geometry",
            Tags = ["a"],
            Lessons = [changed, Lesson("y")],
        };
        from.Place.City = "Balti";

        CourseOperations.Instance.Merge(
            from: from,
            into: into,
            context: _notes.Context);

        Assert.Equal(
            expected:
            [
                "Title: Algebra to Geometry",
                "Place.City: nothing to Balti",
                "Tags: System.Collections.Generic.List`1[System.String] to System.Collections.Generic.List`1[System.String]",
                "Lessons[x].Hour: nothing to 9",
                "Lessons[y]: added",
            ],
            actual: _notes.Lines);
    }

    [Fact]
    public void ANewObjectAndItsKeyAreNoted()
    {
        var into = new Course();
        var from = new Course
        {
            Exam = new()
            {
                Topic = "graphs",
            },
        };

        CourseOperations.Instance.Merge(
            from: from,
            into: into,
            context: _notes.Context);
        CourseOperations.Instance.Merge(
            from: from,
            into: into,
            context: _notes.Context);

        Assert.Equal(
            expected:
            [
                $"Exam: nothing to {typeof(Meeting)}",
                "Exam.Topic: nothing to graphs",
            ],
            actual: _notes.Lines);
    }

    [Fact]
    public void AnEditorChangesTheObjectAndNotesIt()
    {
        var course = new Course
        {
            Hours = 5,
            Tags = ["a"],
        };
        var edit = course.Edit(_notes.Context);

        edit.Title = "Algebra";
        edit.ResetHours();
        edit.Tags.Add("b");
        edit.Tags.Remove("a");
        edit.Lessons.Add(Lesson("x"));
        edit.Lessons.Clear();
        edit.Tasks.Reset();

        Assert.Equal(expected: "Algebra", actual: course.Title);
        Assert.Null(course.Hours);
        Assert.Equal(expected: ["b"], actual: course.Tags);
        Assert.Empty(course.Lessons);
        Assert.Equal(
            expected:
            [
                "Title: nothing to Algebra",
                "Hours: reset 5",
                "Tags[b]: added",
                "Tags[a]: removed",
                "Lessons[x]: added",
                "Lessons: cleared 1",
                "Tasks: reset nothing",
            ],
            actual: _notes.Lines);
    }

    [Fact]
    public void AnEditorWorksWithoutNotes()
    {
        var course = new Course();

        var edit = course.Edit();
        edit.Hours = 3;

        Assert.Equal(expected: 3, actual: course.Hours);
        Assert.Same(expected: course, actual: edit.Value);
    }

    private static Lesson Lesson(string name)
    {
        return new()
        {
            Name = name,
        };
    }
}
