# Anton.Utilities.BasicOperations

Merges, copies and resets objects and lists, and can tell you every change it makes. A source
generator writes the code, so nothing uses reflection at run time and nothing has to be registered.

```csharp
using Anton.Utilities.BasicOperations;

[GenerateOperations]
public sealed class Timetable
{
    public string? Title { get; set; }
    public List<Lesson> Lessons { get; set; } = [];
}

public sealed class Lesson
{
    [Key] public required string Id { get; init; }
    public int? Room { get; set; }
}

Timetable merged = TimetableOperations.Instance.Merge(from: changes, into: timetable);
Timetable copy = TimetableOperations.Instance.Copy(timetable);
```

`Merge` changes and returns `into`, and never keeps a part of `from`. The classes that a class with
`[GenerateOperations]` uses get their operations too, as long as they are in the same project.

## Unset values

The merge has to know what `from` leaves alone, so a property is one of these:

| Property | Not set |
| --- | --- |
| nullable type | null |
| optional wrapper from `Anton.Utilities.Wrappers` | its null value |
| collection that can't be null | empty |
| nested class that can't be null | when none of its own properties is set |

Everything else, such as a plain `int`, is a compile error unless it is a `[Key]`, or a `required`
property of a list item or a nested class. Setting a `List<T>?` to `[]` clears the list.

## How values merge

- Plain values and collections of plain values are replaced whole.
- Nested classes merge property by property. Those from another project do when that project marks
  them with `[GenerateOperations]`, and are replaced whole when nothing in them can change.
  Otherwise they are a compile error, because the objects would share them.
- Items of a list are matched by `[Key]`, on one or more properties or on a method that returns the
  key, and matching items merge. Items whose keys are null match each other.
- `[Immutable]` on a property or a class replaces it whole. The objects then share the value.
- `[OpenHierarchy]` on a base type lets each project add its own implementations. Values of the same
  type merge, and one of a different type replaces the other. A class that merges without this
  attribute can't hold an object of a derived class.
- Objects can nest, but not point back at each other: a child with a `Parent` needs `[Immutable]` on
  that property. Otherwise the objects never end, and you get an `InsufficientExecutionStackException`.
- `[MergeMethod(nameof(Method))]` merges one property with your method.

To replace a generated part of a class, mark a method in it with `[Merge]`, `[Copy]`, `[Empty]` or
`[Reset]`, or write a class that implements `IMerger<T>`, `IBasicOperations<T>` or
`IKeyEqualityComparer<T>`. The generator finds it, and needs a constructor without parameters or a
static `Instance`.

`System.ComponentModel.DataAnnotations` has a `[Key]` too. A project that uses both needs
`global using KeyAttribute = Anton.Utilities.BasicOperations.KeyAttribute;`.

## Properties and editors

`TimetableProperties` has every property as a value, to read, change or reset it in any object:

```csharp
TimetableProperties.Title.Reset(timetable);
TimetableProperties.Lessons.RemoveAll(timetable, x => x.Room == 3);

// Text typed by a user, such as "address.city". Null when there is no such property.
var property = TimetableProperties.All.Find(text, StringComparison.OrdinalIgnoreCase);
```

`timetable.Edit()` returns a struct that writes straight to the object:

```csharp
var edit = timetable.Edit(new(notes));
edit.Title = "Spring";
edit.Lessons.Add(new() { Id = "databases" });
edit.ResetTitle();
```

## Notes

Pass an `INotes` to hear about each change: what was set, reset, added, removed or cleared, at
which path (`Lessons[databases].Room`), with the old and the new value in their own types. Merges,
property objects and editors all write to it. Without one, nothing is recorded or allocated for it.

```csharp
TimetableOperations.Instance.Merge(from: changes, into: timetable, context: new(notes));
```

Handwritten merge methods can take an `OperationContext` as their last parameter to note what they
change. When they don't, the notes say that the value merged, without details.
