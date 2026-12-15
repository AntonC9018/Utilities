# Anton.Utilities

Reusable C# helper libraries targeting `net10.0` and a Roslyn source generator.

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
  Its terms are defined in its [glossary](src/Anton.Utilities.DependencyInjection/GLOSSARY.md).
- **`Anton.Utilities.RichText`** — Rich text AST nodes, `RichTextBuilder`,
  `RichTextInterpolatedStringHandler`, `RichTextFactory`, `RichTextVisitationMap`, and
  `SiblingTracking`. Depends only on `Anton.Utilities`.
- **`Anton.Utilities.RichText.Html`** — Clean standard HTML renderer for `Anton.Utilities.RichText`.
  Depends only on `Anton.Utilities.RichText`.
- **`Anton.Utilities.RichText.Html.Moodle`** — Moodle inline-code HTML renderer layered on
  `Anton.Utilities.RichText.Html`. Depends only on `Anton.Utilities.RichText.Html`.
- **`Anton.Utilities.RichText.Markdown`** — Markdown renderer with fenced code blocks and unescaped
  inline/multiline code. Depends only on `Anton.Utilities.RichText`.
- **`Anton.Utilities.RichText.Docx`** — DOCX OOXML run XML renderer with configurable style IDs
  and `<w:br />` line breaks. Depends only on `Anton.Utilities.RichText`.
- **`Anton.Utilities.Wrappers`** — Roslyn source generator for strongly typed single-value wrappers
  and optional wrappers (`[Wrapper]`). Zero external NuGet dependencies.

## Development

```bash
dotnet build Utilities.slnx -c Release
dotnet test Utilities.slnx -c Release --no-build
```

## License

MIT — see [LICENSE](LICENSE).
