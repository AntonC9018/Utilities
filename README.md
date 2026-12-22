# Anton.Utilities

Reusable C# helper libraries targeting `net10.0` and a Roslyn source generator.

## Packages

- **`Anton.Utilities`** — Bit arrays, enum tables (`OneForEachEnumMember`, `EnumMembers`),
  rented/stack buffers, collection and text/path helpers, `AtomicFilePublisher`,
  `LimitedTaskRunner`, `UnreachableHelper`, `ExplorerHelper`, and `System.Text.Json` converters.
  Zero external NuGet dependencies.
- **`Anton.Utilities.Parsing`** — `SequenceReader`, `Lexer`, and typed lexer exceptions.
  Depends only on `Anton.Utilities`.
- **`Anton.Utilities.DependencyInjection.Helpers`** *(prerelease)* —
  Registers one class under several services, or under every closed form of a generic service.
  Depends only on `Microsoft.Extensions.DependencyInjection`.
- **`Anton.Utilities.DependencyInjection.ScopePlans`** *(prerelease)* —
  Scopes that load what a class needs before creating it, and can be checked in a test.
  Depends only on `Anton.Utilities.DependencyInjection.Helpers` and
  `Microsoft.Extensions.DependencyInjection`. Its terms are defined in its [glossary].
- **`Anton.Utilities.DependencyInjection.CommandDotNet`** *(prerelease)* —
  Gives [CommandDotNet](https://commanddotnet.bilal-fazlani.com) commands their constructor
  parameters from the container, in one invocation scope per run. Depends only on
  `Anton.Utilities.DependencyInjection.ScopePlans` and `CommandDotNet`. See [below](#commands).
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

## Commands

```csharp
var services = new ServiceCollection();
services.AddScopePlans();
services.AddSingleton(settings);
services.AddSeed<Source>();
services.AddInitialized<Schedule, ScheduleLoader>(); // takes Source in its constructor
services.AddArguments<SourceArguments, Source>(a => new Source(a.Directory));
services.AddCommand<QueryCommands>();

var runner = new AppRunner<QueryCommands>();
await using (runner.UseServices(services))
{
    return await runner.RunAsync(args);
}

public sealed class QueryCommands(
    ScopeForkFactory<QueryWorkflow> workflows,
    CancellationToken cancellation)
{
    public async Task Lessons(SourceArguments source)
    {
        // Loads Schedule from the directory in `source`, then creates QueryWorkflow with it.
        await using var scope = await workflows.OpenAsync(supply: null, cancellation);
        scope.Handler.Run();
    }
}
```

In a test, `services.FindPlanErrors()` should be empty: it checks everything the commands and the
handlers they open need, without creating any of it. `services.ReplaceScopeValue(schedule)` runs
the app's own registrations with a fake value.

## Development

```bash
dotnet build Utilities.slnx -c Release
dotnet test Utilities.slnx -c Release --no-build
```

## License

MIT — see [LICENSE](https://github.com/AntonC9018/Utilities/blob/main/LICENSE).

[glossary]: https://github.com/AntonC9018/Utilities/blob/main/src/Anton.Utilities.DependencyInjection.ScopePlans/GLOSSARY.md
