# Anton.Utilities.RichText.Html.Moodle

Moodle HTML renderer for `Anton.Utilities.RichText` nodes (`ToMoodleHtmlString` / `ToMoodleHtml`),
layered on top of `Anton.Utilities.RichText.Html` via `RichTextVisitationMapBuilder`.

Adds the spacing Moodle needs around inline `Code` and `Formula` runs and replaces spaces inside
those runs with non-breaking spaces, without altering plain text, other styled runs, or multiline
code blocks.

## Example

```csharp
using Anton.Utilities.RichText.Html.Moodle;
using static Anton.Utilities.RichText.RichTextFactory;

var html = Create($"Pick {Code("foo <bar>")} or {Bold("baz")}.").ToMoodleHtmlString();
// "Pick <code>foo&#160;&lt;bar&gt;</code> or <b>baz</b>."
```
