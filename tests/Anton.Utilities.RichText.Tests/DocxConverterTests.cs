using System.Xml.Linq;
using Anton.Utilities.RichText.Docx;
using static Anton.Utilities.RichText.RichTextFactory;

namespace Anton.Utilities.RichText.Tests;

public sealed class DocxConverterTests
{
    [Fact]
    public void DocxConverterEmitsRunPropertiesForRichTextStyles()
    {
        var str = Create($"{Bold("bold")}{Italic("italic")}{Caps("caps")}{Code("code")}{Formula("formula")}");

        var result = str.ToDocxRunsXml(new DocxConverterOptions());

        Assert.Contains(expectedSubstring: "<w:b />", actualString: result);
        Assert.Contains(expectedSubstring: "<w:i />", actualString: result);
        Assert.Contains(expectedSubstring: "<w:iCs />", actualString: result);
        Assert.Contains(expectedSubstring: "<w:caps w:val=\"true\" />", actualString: result);
        Assert.Equal(
            expected: 2,
            actual: CountOccurrences(value: result, pattern: "<w:rStyle w:val=\"InlineCodeChar\" />"));
    }

    [Fact]
    public void BoldFormattingIncludesComplexScriptProperty()
    {
        var xml = Bold("مرحبا").ToDocxRunsXml();

        Assert.Contains(expectedSubstring: "<w:b />", actualString: xml);
        Assert.Contains(expectedSubstring: "<w:bCs />", actualString: xml);
    }

    [Fact]
    public void ExplicitNewlinesInsideText_EmitWordLineBreakElements()
    {
        var str = Create($"line1\nline2\r\n{Bold("a\nb")}\n");
        var xml = str.ToDocxRunsXml(new DocxConverterOptions
        {
            WrapInParagraph = true,
        });

        Assert.Equal(
            expected: 4,
            actual: CountOccurrences(value: xml, pattern: "<w:br />"));

        var parsed = XDocument.Parse(xml);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        Assert.Equal(expected: w + "p", actual: parsed.Root?.Name);
        var textValues = parsed.Descendants(w + "t")
            .Select(e => e.Value)
            .ToArray();
        Assert.Equal(
            expected: ["line1", "line2", "a", "b"],
            actual: textValues);
    }

    [Fact]
    public void MultilineCodeBlock_UsesConfigurableCharacterStyleIdAndEmitsLineBreaks()
    {
        var block = MultilineCode(
            code: "int x = 1;\nint y = 2;",
            language: "csharp");

        var defaultXml = block.ToDocxRunsXml();
        Assert.Contains(expectedSubstring: "<w:rStyle w:val=\"CodeBlock\" />", actualString: defaultXml);
        Assert.Contains(expectedSubstring: "<w:br />", actualString: defaultXml);
        Assert.Contains(expectedSubstring: "int x = 1;", actualString: defaultXml);
        Assert.Contains(expectedSubstring: "int y = 2;", actualString: defaultXml);

        var customXml = block.ToDocxRunsXml(new DocxConverterOptions
        {
            CodeBlockCharacterStyleId = "CustomListingCharStyle",
        });
        Assert.Contains(expectedSubstring: "<w:rStyle w:val=\"CustomListingCharStyle\" />", actualString: customXml);

        var unstyledXml = block.ToDocxRunsXml(new DocxConverterOptions
        {
            CodeBlockCharacterStyleId = null,
        });
        Assert.DoesNotContain(expectedSubstring: "<w:rStyle", actualString: unstyledXml);
        Assert.DoesNotContain(expectedSubstring: "<w:rPr", actualString: unstyledXml);
    }

    [Fact]
    public void InlineCodeStyleId_IsConfigurable()
    {
        Assert.Equal(expected: "InlineCodeChar", actual: DocxConverterOptions.Default.InlineCodeStyleId);
        Assert.Equal(expected: "CodeBlock", actual: DocxConverterOptions.Default.CodeBlockCharacterStyleId);
        Assert.Equal(expected: DocxConverterOptions.Default, actual: new DocxConverterOptions());

        var code = Code("x");

        var customXml = code.ToDocxRunsXml(new DocxConverterOptions
        {
            InlineCodeStyleId = "MonoChar",
        });
        Assert.Contains(expectedSubstring: "<w:rStyle w:val=\"MonoChar\" />", actualString: customXml);

        var disabledXml = code.ToDocxRunsXml(new DocxConverterOptions
        {
            InlineCodeStyleId = null,
        });
        Assert.DoesNotContain(expectedSubstring: "<w:rStyle", actualString: disabledXml);
        Assert.DoesNotContain(expectedSubstring: "<w:rPr", actualString: disabledXml);
    }

    [Fact]
    public void CombinedRunPropertiesFollowWordprocessingMlOrder()
    {
        var xml = Styled("formatted", StyleFlags.Code | StyleFlags.Bold)
            .ToDocxRunsXml(new DocxConverterOptions
            {
                InlineCodeStyleId = "Inline",
            });
        var parsed = XDocument.Parse(xml);
        XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var childNames = parsed
            .Descendants(word + "rPr")
            .First()
            .Elements()
            .Select(element => element.Name.LocalName)
            .ToArray();

        Assert.Equal(expected: new[] { "rStyle", "b", "bCs" }, actual: childNames);
    }

    [Fact]
    public void CustomNode_CanExtendDocxVisitationMap()
    {
        var doc = Create($"A{new TabNode()}B");
        var map = DocxConverter.CreateVisitationMapBuilder()
            .Override<TabNode>(static next => (node, visitor) =>
            {
                var writer = visitor.GetXmlWriter();
                writer.WriteStartElement("w", "r", "http://schemas.openxmlformats.org/wordprocessingml/2006/main");
                writer.WriteStartElement("w", "tab", "http://schemas.openxmlformats.org/wordprocessingml/2006/main");
                writer.WriteEndElement();
                writer.WriteEndElement();
                next(node, visitor);
            })
            .Build();

        var xml = doc.ToDocxRunsXml(new DocxConverterOptions
        {
            VisitationMap = map,
        });
        Assert.Contains(expectedSubstring: "<w:tab />", actualString: xml);
    }

    [Fact]
    public void DefaultRichTextItems_ConvertsAsEmpty()
    {
        var defaultRichText = new RichText
        {
            Items = default,
        };

        Assert.Equal(expected: "", actual: defaultRichText.ToDocxRunsXml());
    }

    private sealed class TabNode : IRichTextNode;

    private static int CountOccurrences(string value, string pattern)
    {
        int count = 0;
        int index = 0;
        while ((index = value.IndexOf(value: pattern, startIndex: index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += pattern.Length;
        }

        return count;
    }
}
