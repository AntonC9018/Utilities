# Anton.Utilities.RichText.Docx

DOCX OOXML run converter for `Anton.Utilities.RichText` nodes (`ToDocxRunsXml`),
emitting WordprocessingML `<w:r>` fragments (or `<w:p>`-wrapped runs) with configurable
inline-code and code-block style IDs and `<w:br />` line breaks without external OOXML
dependencies.

## Example

```csharp
using Anton.Utilities.RichText.Docx;
using static Anton.Utilities.RichText.RichTextFactory;

var xml = Create($"Hello {Bold("world")}\nNext line").ToDocxRunsXml();
```
