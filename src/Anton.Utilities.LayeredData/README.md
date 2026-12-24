# Anton.Utilities.LayeredData

Configs made of layers: a course changes a few values of a teacher's config, which changes a few of
the defaults. The package merges the layers and gives you the final values. Its source generator
writes the code that merges, copies, checks, serializes and registers each config, so nothing uses
reflection at run time.

## A config

Put `[LayeredData]` on a partial class:

```csharp
using Anton.Utilities.LayeredData;

[LayeredData]
public sealed partial class CalendarConfig
{
    [Default("Lessons")] public string? Name { get; set; }
    [Optional] public string? Color { get; set; }
    public TimeSpan? Duration { get; set; }
    public List<Reminder> Reminders { get; set; } = [];
}

public sealed class Reminder
{
    [Key] public required string Channel { get; init; }
    public int? Minutes { get; set; }
}
```

Register every project that has layered data. The method is named after the last part of the
assembly name, so `Company.Calendar` gets `AddCalendarLayeredData`. When two projects end in the same
word, name one of them with `[assembly: LayeredDataModule("CompanyCalendar")]`:

```csharp
services.AddCalendarLayeredData();
services.AddSingleton<IMarkerDataHelper, CourseHelper>();
```

`IMarkerDataHelper` is yours: it says which layers apply in the current scope. A project that isn't
registered is reported when something needs its types, with the method to call.

Set values in the layers, and read the result:

```csharp
var tree = provider.GetRequiredService<TreeBuilder>();
tree.Defaults.Builder<CalendarConfig>().Value().Duration = TimeSpan.FromMinutes(90);
var course = tree.AddNode(new Layer("Databases"));
course.Builder<CalendarConfig>().Value().Name = "Databases";

// In a scope whose marker leads to the course:
var config = scope.GetRequiredService<DataProvider<BuiltCalendarConfig>>().Get();
```

`DataProvider<CalendarConfig>` returns the merged config as it was written, with nulls where no layer
sets a value. `BuiltCalendarConfig` is generated: its values are checked, have their defaults, and
can't change.

## Unset values

A layer has to be able to leave a property alone, so a property is one of these:

| Property | Not set |
| --- | --- |
| nullable type | null |
| optional wrapper from `Anton.Utilities.Wrappers` | its null value |
| collection that can't be null | empty |
| nested class that can't be null | when none of its own properties is set |

Everything else, such as a plain `int`, is a compile error unless it is a `[Key]`, or a `required`
property of a list item or a nested class. Setting a `List<T>?` to `[]` clears the list of the
layers above.

## Merging

- Plain values and collections of plain values are replaced whole.
- Nested classes are merged property by property. Classes from another project are replaced whole,
  unless that project marks them with `[LayeredPart]`.
- Items of a list are matched by `[Key]`, on one or more properties or on a method that returns the
  key, and matching items are merged. Items whose keys are null match each other.
- `[Immutable]` on a property or a class replaces it whole. Layers then share the value.
- `[OpenHierarchy]` on a base type lets each project add its own implementations. Values of the same
  type are merged, and one of a different type replaces the other. A class that is merged without
  this attribute can't hold an object of a derived class.
- `[MergeMethod(nameof(Method))]` merges one property with your method.

To replace a generated part of a class, mark a method in it with `[Merge]`, `[Copy]`, `[Empty]` or
`[Reset]`, or write a class that implements `IMerger<T>`, `IBasicOperations<T>`,
`IKeyEqualityComparer<T>` or `IDataMapper<TFrom, TTo>`. The generator finds and registers it.

## The built class

- A value that no layer sets is an error naming the config and the property. `[Optional]` lets it
  stay null, `[Default(value)]` and `[DefaultMethod(nameof(Method))]` fill it in.
- Attributes from `System.ComponentModel.DataAnnotations` are checked. That namespace has a
  `[Key]` too, so a file that uses both needs
  `using KeyAttribute = Anton.Utilities.LayeredData.KeyAttribute;`.
- `[Validate]` marks a static method that takes the built class, and throws or returns the problems
  as `IEnumerable<string>`.
- A nested class or list item gets its own built class when it has `[Built]`. Otherwise the built
  config holds it as it is.
- When the result has to look different, write an `IDataMapper<TConfig, TBuilt>`, and put
  `partial` on the class it creates.

## Serialization

`TreeSerializer` saves the layers as JSON, each config under its class name or
`[LayeredData(Key = "...")]`. Values that aren't set are left out, and private setters of your own
classes are saved as well. The usual `System.Text.Json` attributes work.

Two warnings tell you before a file does. `AUL0026` marks a class that would be saved but couldn't
be read back, and `AUL0025` two types that would be saved under the same name.

Add converters and `IJsonTypeInfoResolver`s with
`services.ConfigureNodeDataJsonSerialization(...)`. A type from a library without either is only
reported when a layer sets it.
