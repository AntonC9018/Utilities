# Anton.Utilities.Generators

The source generator behind these packages. They bring it along, so don't install it yourself:

- `Anton.Utilities.BasicOperations`
- `Anton.Utilities.Building`
- `Anton.Utilities.Layers`
- `Anton.Utilities.Layers.Json`
- `Anton.Utilities.ScopedConfigs`

It writes code only for the packages that a project references. A class with `[LayeredData]` gets
JSON code when `Anton.Utilities.Layers.Json` is there, for example, and a built class when
`Anton.Utilities.Building` is.
