# Anton.Utilities.RichText

Core rich text AST nodes, `RichTextBuilder`, `RichTextInterpolatedStringHandler`,
`RichTextFactory` helpers, and extensible visitor infrastructure (`RichTextVisitationMap`,
`RichTextVisitor`, and `SiblingTracking`).

`Href` destinations accept only absolute `http`, `https`, and `mailto` URLs. Other schemes
throw `ArgumentException` when the `Href` is constructed.

## Example

```csharp
using Anton.Utilities.RichText;
using static Anton.Utilities.RichText.RichTextFactory;

var note = Create($"Pick the {Bold("correct")} answer for {Code("x > 0")}.");
```
