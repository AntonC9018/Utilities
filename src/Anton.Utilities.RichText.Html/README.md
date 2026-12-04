# Anton.Utilities.RichText.Html

HTML renderer for `Anton.Utilities.RichText` nodes (`ToHtmlString` / `ToHtml`), producing
clean standard HTML by default with an explicit `MoodleInlineCodeSpacing` opt-in option.

## Example

```csharp
using Anton.Utilities.RichText.Html;
using static Anton.Utilities.RichText.RichTextFactory;

var html = Create($"Pick the {Bold("correct")} answer.").ToHtmlString();
// "Pick the <b>correct</b> answer."
```
