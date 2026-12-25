# Anton.Utilities.Layers

Configs made of layers: the defaults, then a file, then the command line, each changing a few values
of what came before. You get the combined config, and can ask which layer a value came from.

It builds on [`Anton.Utilities.BasicOperations`][basic-operations], which says how values merge and
how to leave one unset.

## Layers in a list

Put `[LayeredData]` on a partial class:

```csharp
using Anton.Utilities.Layers;

[LayeredData]
public sealed partial class ExamConfig
{
    public string? Name { get; set; }
    public TimeSpan? Duration { get; set; }
    public List<string> Rooms { get; set; } = [];
}

var layers = new LayerStack();
var defaults = layers.Add(new("Defaults"));
defaults.Builder<ExamConfig>().Value().Duration = TimeSpan.FromMinutes(90);

var flags = layers.Add(new("Command line"));
flags.Builder<ExamConfig>().Value().Name = "Databases";

// Null when no layer has anything for the config.
ExamConfig? exam = layers.ConstructValue<ExamConfig>();
```

Nothing needs a container. Updates that ask for services get them from the provider passed to
`ConstructValue`.

## Updates

A value merges into what the layers before it made. An update changes it instead, so it can also
take things away:

```csharp
var builder = flags.Builder<ExamConfig>();
builder.Reset(ExamConfigProperties.Name);
builder.Clear(ExamConfigProperties.Rooms);
builder.RemoveItem(ExamConfigProperties.Rooms, "B12");
builder.Edit(edit => edit.Duration *= 2);
```

Values and updates of a layer apply in the order in which they were added. Updates run every time
the config is constructed, so they should only change the value they get. For one that needs its own
class, implement `IUpdater<T>`.

## Where a value came from

Pass notes to `ConstructValue`. `LastLayers` only remembers who changed each property last:

```csharp
var origins = new LastLayers();
layers.ConstructValue<ExamConfig>(notes: origins);
LayerData? layer = origins.Of(ExamConfigProperties.Name);
```

`LayerHistory` lists every change, with its layer, its updater and what happened. Neither keeps
values, except in the paths of list items: those have the key of the item, or the item itself when
the list has no keys. To keep more, such as the old and the new value, implement `ILayerNotes`.

`AddUpdate` with a delegate gives you the config itself, and the notes can then only say that the
update ran. `Edit` notes each change.

## Layers in a tree

When layers belong to things inside each other, such as a teacher, their courses and the lessons,
use a `TreeBuilder`. A config is constructed for a path from the root:

```csharp
var tree = new TreeBuilder();
tree.Defaults.Builder<ExamConfig>().Value().Duration = TimeSpan.FromMinutes(90);
var course = tree.AddNode(new("Databases"));
course.Builder<ExamConfig>().Value().Name = "Databases";

var path = new NodePath<MutableNode>([tree.BaseNode, course.Node]);
var exam = path.ConstructValue<ExamConfig>();
```

Any number of threads can construct configs at once, as long as nothing changes the layers
meanwhile. Finish them before the application starts reading, or use a lock.

`Anton.Utilities.ScopedConfigs` reads configs from the container for whatever the current scope is
about, and `Anton.Utilities.Layers.Json` saves layers and reads them back.

[basic-operations]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.BasicOperations/README.md
