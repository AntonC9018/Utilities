# Anton.Utilities

Reusable C# helper libraries targeting `net10.0` and a Roslyn source generator.

## Packages

- **`Anton.Utilities`** — Bit arrays, enum tables (`OneForEachEnumMember`, `EnumMembers`),
  rented/stack buffers, collection and text/path helpers, `AtomicFilePublisher`,
  `LimitedTaskRunner`, `UnreachableHelper`, `ExplorerHelper`, and `System.Text.Json` converters.
  Zero external NuGet dependencies.
- **`Anton.Utilities.Parsing`** — `SequenceReader`, `Lexer`, and typed lexer exceptions.
  Depends only on `Anton.Utilities`.
- **[`Anton.Utilities.DependencyInjection.Helpers`][di-helpers]** *(prerelease)* —
  Registers one class under several services, or under every closed form of a generic service.
  Depends only on `Microsoft.Extensions.DependencyInjection.Abstractions`.
- **[`Anton.Utilities.DependencyInjection.ScopePlans`][di-scopeplans]** *(prerelease)* —
  Scopes that load what a class needs before creating it, and can be checked in a test.
  Depends only on `Anton.Utilities.DependencyInjection.Helpers` and
  `Microsoft.Extensions.DependencyInjection.Abstractions`.
- **[`Anton.Utilities.DependencyInjection.CommandDotNet`][di-commanddotnet]** *(prerelease)* —
  Gives [CommandDotNet](https://commanddotnet.bilal-fazlani.com) commands their constructor
  parameters from the container, in one scope per run. Depends only on
  `Anton.Utilities.DependencyInjection.ScopePlans`, `CommandDotNet` and
  `Microsoft.Extensions.DependencyInjection`.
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

MIT — see [LICENSE](https://github.com/AntonC9018/Utilities/blob/main/LICENSE).

[di-helpers]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.DependencyInjection.Helpers/README.md
[di-scopeplans]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.DependencyInjection.ScopePlans/README.md
[di-commanddotnet]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.DependencyInjection.CommandDotNet/README.md
