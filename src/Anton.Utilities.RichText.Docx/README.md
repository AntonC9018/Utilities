# Anton.Utilities.RichText.Docx

DOCX OOXML run converter for `Anton.Utilities.RichText` nodes (`ToDocxRunsXml`),
emitting WordprocessingML `<w:r>` fragments (or `<w:p>`-wrapped runs) with configurable
inline-code and code-block character style IDs and `<w:br />` line breaks without external OOXML
dependencies. `CodeBlockCharacterStyleId` supplies the style applied through `<w:rStyle>` to
multiline code runs, so it must identify a character style or a linked style with a character
style component. Set it to `null` to omit the style. `DocxConverterOptions.Default` uses
`InlineCodeChar` and `CodeBlock`.

## Example

```csharp
using Anton.Utilities.RichText.Docx;
using static Anton.Utilities.RichText.RichTextFactory;

var xml = Create($"Hello {Bold("world")}\nNext line").ToDocxRunsXml();
```
