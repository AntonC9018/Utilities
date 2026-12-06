using System.Buffers;
using System.Text;
using System.Xml;

namespace Anton.Utilities.RichText.Docx;

public sealed record DocxConverterOptions
{
    public const string DefaultInlineCodeStyleId = "InlineCodeChar";
    public const string DefaultCodeBlockCharacterStyleId = "CodeBlock";

    public static DocxConverterOptions Default { get; } = new();

    public bool WrapInParagraph { get; init; }

    public string? InlineCodeStyleId { get; init; } = DefaultInlineCodeStyleId;

    public string? CodeBlockCharacterStyleId { get; init; } = DefaultCodeBlockCharacterStyleId;

    public RichTextVisitationMap? VisitationMap { get; init; }
}

public static class DocxConverter
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private static readonly SearchValues<char> NewlineChars = SearchValues.Create("\r\n");

    private static readonly XmlWriterSettings FragmentWriterSettings = new()
    {
        OmitXmlDeclaration = true,
        Indent = false,
        ConformanceLevel = ConformanceLevel.Fragment,
    };

    public static readonly Key<XmlWriter> WriterKey = new(new("DocxXmlWriter"));
    public static readonly Key<DocxConverterOptions> OptionsKey = new(new("DocxConverterOptions"));

    private static readonly RichTextVisitationMap DefaultVisitationMap =
        CreateVisitationMapBuilder().Build();

    public static XmlWriter GetXmlWriter(this RichTextVisitor visitor)
    {
        return visitor.Data.Get(WriterKey);
    }

    public static DocxConverterOptions GetDocxOptions(this RichTextVisitor visitor)
    {
        return visitor.Data.Get(OptionsKey);
    }

    public static RichTextVisitationMapBuilder CreateVisitationMapBuilder()
    {
        return RichTextVisitorDefaults.CreateBuilder()
            .Override<PlainText>(static next => (node, visitor) =>
            {
                WriteStyledRun(visitor, node.Text, StyleFlags.None);
                next(node, visitor);
            })
            .Override<StyledText>(static next => (node, visitor) =>
            {
                WriteStyledRun(visitor, node.Text, node.Style);
                next(node, visitor);
            })
            .Override<MultilineCodeBlock>(static next => (node, visitor) =>
            {
                WriteCodeBlock(visitor, node);
                next(node, visitor);
            })
            .Default<Href>()
            .Default<RichText>();
    }

    public static void ToDocxRunsXml(
        this IRichTextNode richText,
        StringBuilder sb)
    {
        ToDocxRunsXml(richText, sb, DocxConverterOptions.Default);
    }

    public static void ToDocxRunsXml(
        this IRichTextNode richText,
        StringBuilder sb,
        DocxConverterOptions options)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(sb);
        ArgumentNullException.ThrowIfNull(options);

        using var xmlWriter = XmlWriter.Create(sb, FragmentWriterSettings);
        if (options.WrapInParagraph)
        {
            WriteWordStartElement(xmlWriter, "p");
        }

        var visitor = (options.VisitationMap ?? DefaultVisitationMap).CreateVisitor();
        visitor.Data.Add(WriterKey, xmlWriter);
        visitor.Data.Add(OptionsKey, options);
        visitor.Visit(richText);

        if (options.WrapInParagraph)
        {
            xmlWriter.WriteEndElement();
        }

        xmlWriter.Flush();
    }

    public static string ToDocxRunsXml(
        this IRichTextNode richText)
    {
        return ToDocxRunsXml(richText, DocxConverterOptions.Default);
    }

    public static string ToDocxRunsXml(
        this IRichTextNode richText,
        DocxConverterOptions options)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(options);
        var sb = new StringBuilder();
        ToDocxRunsXml(richText, sb, options);
        return sb.ToString();
    }

    private static void WriteCodeBlock(RichTextVisitor visitor, MultilineCodeBlock node)
    {
        if (node.Code.Length == 0)
        {
            return;
        }

        var writer = visitor.GetXmlWriter();
        var options = visitor.GetDocxOptions();
        WriteWordStartElement(writer, "r");
        if (!string.IsNullOrEmpty(options.CodeBlockCharacterStyleId))
        {
            WriteWordStartElement(writer, "rPr");
            WriteWordElementWithVal(writer, localName: "rStyle", val: options.CodeBlockCharacterStyleId);
            writer.WriteEndElement();
        }

        WriteTextWithLineBreaks(writer, node.Code);
        writer.WriteEndElement();
    }

    private static void WriteStyledRun(RichTextVisitor visitor, string text, StyleFlags style)
    {
        if (text.Length == 0)
        {
            return;
        }

        var writer = visitor.GetXmlWriter();
        var options = visitor.GetDocxOptions();
        WriteWordStartElement(writer, "r");
        WriteRunProperties(writer, style, options.InlineCodeStyleId);
        WriteTextWithLineBreaks(writer, text);
        writer.WriteEndElement();
    }

    private static bool HasRunProperties(StyleFlags style, string? inlineCodeStyleId)
    {
        if (style == StyleFlags.None)
        {
            return false;
        }

        if ((style & (StyleFlags.Bold | StyleFlags.Italic | StyleFlags.Caps)) != 0)
        {
            return true;
        }

        if ((style & (StyleFlags.Code | StyleFlags.Formula)) != 0)
        {
            if (!string.IsNullOrEmpty(inlineCodeStyleId))
            {
                return true;
            }
        }

        return false;
    }

    private static void WriteRunProperties(
        XmlWriter writer,
        StyleFlags style,
        string? inlineCodeStyleId)
    {
        if (!HasRunProperties(style, inlineCodeStyleId))
        {
            return;
        }

        WriteWordStartElement(writer, "rPr");

        if ((style & (StyleFlags.Code | StyleFlags.Formula)) != 0
            && !string.IsNullOrEmpty(inlineCodeStyleId))
        {
            WriteWordElementWithVal(writer, localName: "rStyle", val: inlineCodeStyleId);
        }

        if (style.HasFlag(StyleFlags.Bold))
        {
            WriteWordEmptyElement(writer, "b");
            WriteWordEmptyElement(writer, "bCs");
        }

        if (style.HasFlag(StyleFlags.Italic))
        {
            WriteWordEmptyElement(writer, "i");
            WriteWordEmptyElement(writer, "iCs");
        }

        if (style.HasFlag(StyleFlags.Caps))
        {
            WriteWordElementWithVal(writer, localName: "caps", val: "true");
        }

        writer.WriteEndElement();
    }

    private static void WriteTextWithLineBreaks(XmlWriter writer, string text)
    {
        var remaining = text.AsSpan();
        if (remaining.IndexOfAny(NewlineChars) < 0)
        {
            WriteTextSegment(writer, text);
            return;
        }

        while (remaining.Length > 0)
        {
            int newlineIndex = remaining.IndexOfAny(NewlineChars);
            if (newlineIndex < 0)
            {
                WriteTextSegment(writer, remaining.ToString());
                break;
            }

            if (newlineIndex > 0)
            {
                WriteTextSegment(writer, remaining[..newlineIndex].ToString());
            }

            WriteWordEmptyElement(writer, "br");

            int advance = 1;
            if (remaining[newlineIndex] == '\r'
                && newlineIndex + 1 < remaining.Length)
            {
                if (remaining[newlineIndex + 1] == '\n')
                {
                    advance = 2;
                }
            }

            remaining = remaining[(newlineIndex + advance)..];
        }
    }

    private static void WriteTextSegment(XmlWriter writer, string text)
    {
        WriteWordStartElement(writer, "t");
        writer.WriteAttributeString(
            prefix: "xml",
            localName: "space",
            ns: XmlNamespace,
            value: "preserve");
        writer.WriteString(text);
        writer.WriteEndElement();
    }

    private static void WriteWordStartElement(XmlWriter writer, string localName)
    {
        writer.WriteStartElement(
            prefix: "w",
            localName: localName,
            ns: WordNamespace);
    }

    private static void WriteWordEmptyElement(XmlWriter writer, string localName)
    {
        WriteWordStartElement(writer, localName);
        writer.WriteEndElement();
    }

    private static void WriteWordElementWithVal(
        XmlWriter writer,
        string localName,
        string val)
    {
        WriteWordStartElement(writer, localName);
        writer.WriteAttributeString(
            prefix: "w",
            localName: "val",
            ns: WordNamespace,
            value: val);
        writer.WriteEndElement();
    }
}
