# Anton.Utilities.ScopedConfigs

Gives services the layered config for whatever their scope is about. The config comes from a tree of
layers, as in [`Anton.Utilities.Layers`][layers].

Register every project that has layered data. The method is named after the last part of the
assembly name, so `Company.Calendar` gets `AddCalendarLayeredData`. When two projects end in the
same word, name one of them with `[assembly: LayeredDataModule("CompanyCalendar")]`:

```csharp
services.AddCalendarLayeredData();
services.AddSingleton<IMarkerDataHelper, CourseHelper>();
```

`IMarkerDataHelper` is yours: it says which layers apply in the current scope. Set values in the
`TreeBuilder` that is registered, and ask for the result in a scope:

```csharp
var tree = provider.GetRequiredService<TreeBuilder>();
var course = tree.AddNode(new("Databases"));
course.Builder<CalendarConfig>().Value().Name = "Databases";

// In a scope whose marker leads to the course:
var config = scope.GetRequiredService<DataProvider<CalendarConfig>>().Get();
```

The config is as the layers wrote it, with nulls where none sets a value. To get final values, also
install [`Anton.Utilities.Building`][building] and use `DataProvider<BuiltCalendarConfig>`. A config
gets that class without `[Built]`.

A project that isn't registered is reported when something needs its types, with the method to call.

[layers]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.Layers/README.md
[building]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.Building/README.md
