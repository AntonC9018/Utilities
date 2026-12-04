# Anton.Utilities.RichText.Html

HTML renderer for `Anton.Utilities.RichText` nodes (`ToHtmlString` / `ToHtml`), producing
clean standard HTML by default. `MoodleInlineCodeSpacing` adds the spacing Moodle needs around
inline `Code` and `Formula` runs and replaces spaces inside those runs with non-breaking spaces.
It does not change plain text, other styled runs, or multiline code blocks.

## Example

```csharp
using Anton.Utilities.RichText.Html;
using static Anton.Utilities.RichText.RichTextFactory;

var html = Create($"Pick the {Bold("correct")} answer.").ToHtmlString();
// "Pick the <b>correct</b> answer."
```
