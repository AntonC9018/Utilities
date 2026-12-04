# Anton.Utilities.RichText

Core rich text AST nodes, `RichTextBuilder`, `RichTextInterpolatedStringHandler`,
`RichTextFactory` helpers, and visitor infrastructure (`IRichTextVisitor` and
`RichTextVisitationMap`).

## Example

```csharp
using Anton.Utilities.RichText;
using static Anton.Utilities.RichText.RichTextFactory;

var note = Create($"Pick the {Bold("correct")} answer for {Code("x > 0")}.");
```
