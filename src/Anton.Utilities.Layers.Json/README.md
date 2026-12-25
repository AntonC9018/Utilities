# Anton.Utilities.Layers.Json

Saves the layers of [`Anton.Utilities.Layers`][layers] as JSON and reads them back. The generated
code tells `System.Text.Json` about every config, so nothing uses reflection.

```csharp
using Anton.Utilities.Layers;
using Anton.Utilities.Layers.Json;

// Named after the last part of the assembly name, here Company.Exams.
var serializer = new LayerSerializer([ExamsLayeredData.Json]);

await serializer.SerializeValues(layers, output);
await serializer.DeserializeValues(
    input,
    findLayer: (layer, _) => layers.Add(layer ?? Layer.Unnamed));
```

Pass the module of every project that has configs. With a container, the generated
`services.AddExamsLayeredData()` registers a `LayerSerializer` that knows them.

- Each config is saved under its class name or `[LayeredData(Key = "...")]`. Values that aren't set
  are left out, and private setters of your own classes are saved as well. The
  `System.Text.Json` attributes for names, order, converters, constructors, and ignored, included
  and required members work. Others are reported as `AUL0020`.
- Only values are saved. Updates are code, so they aren't.
- Two diagnostics tell you before a file does. `AUL0026` marks a class that would be saved but
  couldn't be read back whole, and `AUL0025` two things that would be saved under the same name.
- When a file can't be read, no layer changes.
- Add converters and `IJsonTypeInfoResolver`s with the second parameter of the constructor, or with
  `services.ConfigureNodeDataJsonSerialization(...)`. A type from a library without either is only
  reported when a layer sets it.

[layers]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.Layers/README.md
