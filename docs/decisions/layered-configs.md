# Layered configs

- **Status:** accepted 2026-12-25, before the first release.
- **Scope:** how `Anton.Utilities.LayeredData`, which was never released, was split, and what the
  parts can do that it couldn't.

## Problem

One package did three jobs: it merged and copied objects, turned them into final values, and
combined the layers of a config for a DI scope. Each is useful by itself. An app with three layers
in a list had to take a tree, a container and a scope to get them combined. Nothing could say which
layer a value came from.

## Decision

### Packages

| Package | Job | Builds on |
| --- | --- | --- |
| `Trees` | walk over any tree | |
| `BasicOperations` | merge, copy, reset, properties, notes | |
| `Building` | final values from incomplete ones | |
| `Layers` | combine named layers, in a list or a tree | `BasicOperations`, `Trees` |
| `Layers.Json` | save layers and read them back, with or without DI | `Layers`, and `.Options` and `.DependencyInjection.Abstractions` of `Microsoft.Extensions` |
| `ScopedConfigs` | read configs in a DI scope | `Layers`, `Microsoft.Extensions.DependencyInjection.Abstractions` |
| `Generators` | the one source generator | |

- **One generator for all of them.** The parts write into the same classes, so several generators
  would repeat the same analysis and could disagree. It writes only what the referenced packages
  can use. The packages depend on it instead of containing it, because a project that references two
  of them would otherwise run it twice.
- **`ScopedConfigs` doesn't need `Building`.** The generator connects them when both are there.

### No container

Generated operations are static objects that call each other directly, and so are handwritten ones,
which need a constructor without parameters or a static `Instance`. The members of an open hierarchy
register themselves when their assembly loads. Only updates can ask for services.

### Notes

- **Notes go to an interface** that is passed in, `INotes`, and each app decides what to keep. The
  library keeps nothing by itself, and allocates nothing for notes that nobody asked for.
- **Values keep their types.** The methods are generic, so nothing is boxed.
- **Changes are noted where they are made,** by merges, property objects and editors. Comparing the
  config before and after an update would need a copy of it, and couldn't tell a value that was set
  again from one that was left alone.
- **The two recorders that ship keep no values,** only the layers and paths. Configs can hold
  secrets, and later layers change the same objects. A path does name list items, by their key or,
  in a list without keys, by the item itself.

### Editors and properties

- **Editors are structs** that write straight to the object.
- **Properties are generated objects,** such as `ExamConfigProperties.Name`, and not expression
  lambdas, which allocate a tree on each call. They can also be found by text, for settings that a
  user names.
- **Editors have no editors for nested objects.** Neither ScheduleLib nor MoodleTestGen changes a
  part of a nested object in an update. The editor has `SetX` and `ResetX` for them, which leaves
  the name `X` free to add this later.

## Left out

- A package that loads settings files into layers: only one app needs it so far.
- Saving updates as JSON, such as "remove this item".
- An analyzer rule against updates that change a config without a note. `Edit` can't forget one.
