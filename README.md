# Anton.Utilities

Reusable C# helper libraries targeting `net10.0`.

## Packages

- **`Anton.Utilities`** — Bit arrays, enum tables (`OneForEachEnumMember`, `EnumMembers`),
  rented/stack buffers, collection and text/path helpers, `AtomicFilePublisher`,
  `LimitedTaskRunner`, `UnreachableHelper`, `ExplorerHelper`, and `System.Text.Json` converters.
  Zero external NuGet dependencies.
- **`Anton.Utilities.Parsing`** — `SequenceReader`, `Lexer`, and typed lexer exceptions.
  Depends only on `Anton.Utilities`.
- **`Anton.Utilities.DependencyInjection`** *(prerelease prototype)* —
  `Microsoft.Extensions.DependencyInjection` registration helpers, generic reflection helpers, and
  `ScopePlans`. Depends only on `Microsoft.Extensions.DependencyInjection`.
- **`Anton.Utilities.Wrappers`** — a source generator for strongly typed wrappers and optional
  wrappers around single values.

## Development

```bash
dotnet build Utilities.slnx -c Release
dotnet test Utilities.slnx -c Release --no-build
```

## License

MIT — see [LICENSE](LICENSE).
