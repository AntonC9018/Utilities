# Anton.Utilities.RichText.Markdown

Markdown renderer for `Anton.Utilities.RichText` nodes (`ToMarkdownString` / `ToMarkdown`),
supporting fenced code blocks with optional language tags and verbatim (unescaped) inline
and multiline code.

## Example

```csharp
using Anton.Utilities.RichText.Markdown;
using static Anton.Utilities.RichText.RichTextFactory;

var md = MultilineCode(code: "int x = a_b * 2;", language: "csharp").ToMarkdownString();
```
