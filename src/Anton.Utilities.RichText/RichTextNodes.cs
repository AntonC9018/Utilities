using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Anton.Utilities.RichText;

public interface IRichTextNode
{
}

[Flags]
public enum StyleFlags
{
    None = 0,
    Italic = 1 << 0,
    Bold = 1 << 1,
    Code = 1 << 2,
    Formula = 1 << 3,
    Caps = 1 << 4,
}

public sealed class StyledText : IRichTextNode
{
    public required string Text { get; init; }
    public required StyleFlags Style { get; init; }

    public override string ToString() => Text;
}

public sealed class Href : IRichTextNode
{
    private Uri _url = null!;

    /// <summary>Destination using only the http, https, or mailto schemes.</summary>
    public required Uri Url
    {
        get => _url;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!value.IsAbsoluteUri || value.Scheme is not ("http" or "https" or "mailto"))
            {
                throw new ArgumentException(
                    message: "Only http, https, and mailto URLs are allowed.",
                    paramName: nameof(value));
            }

            _url = value;
        }
    }
    public required IRichTextNode Text { get; init; }

    public override string ToString() => Text.ToString() ?? "";
}

public sealed class RichText : IRichTextNode
{
    public static RichText Empty { get; } = new()
    {
        Items = [],
    };

    public required ImmutableArray<IRichTextNode> Items { get; init; }

    public override string ToString() => Items.IsDefaultOrEmpty ? "" : string.Join("", Items);
}

public sealed class PlainText : IRichTextNode
{
    public required string Text { get; init; }

    public override string ToString() => Text;
}

public sealed class MultilineCodeBlock : IRichTextNode
{
    public required string Code { get; init; }
    private string? _language;
    public string? Language
    {
        get => _language;
        init
        {
            if (value is not null && value.Any(char.IsWhiteSpace) || value?.Contains('`') == true)
            {
                throw new ArgumentException(
                    message: "Language must not contain whitespace or backticks.",
                    paramName: nameof(value));
            }

            _language = value;
        }
    }

    public override string ToString() => Code;
}

public readonly record struct HrefBuilder(Uri Url)
{
    public Href Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Text(new PlainText
        {
            Text = text,
        });
    }

    public Href Text(RichTextInterpolatedStringHandler handler)
    {
        return Text(handler.Build());
    }

    public Href Text(IRichTextNode text)
    {
        ArgumentNullException.ThrowIfNull(Url);
        ArgumentNullException.ThrowIfNull(text);
        return new()
        {
            Url = Url,
            Text = text,
        };
    }
}

public static class RichTextFactory
{
    public static IRichTextNode Create(RichTextInterpolatedStringHandler handler)
    {
        return handler.Build();
    }

    public static StyledText Styled(string text, StyleFlags style)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new()
        {
            Text = text,
            Style = style,
        };
    }

    public static PlainText Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new()
        {
            Text = text,
        };
    }

    public static StyledText Italic(string text)
    {
        return Styled(text, StyleFlags.Italic);
    }

    public static StyledText Bold(string text)
    {
        return Styled(text, StyleFlags.Bold);
    }

    public static StyledText Code(string text)
    {
        return Styled(text, StyleFlags.Code);
    }

    public static StyledText Formula(string text)
    {
        return Styled(text, StyleFlags.Formula);
    }

    public static StyledText Caps(string text)
    {
        return Styled(text, StyleFlags.Caps);
    }

    public static MultilineCodeBlock MultilineCode(string code, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(code);
        return new()
        {
            Code = code,
            Language = language,
        };
    }

    public static HrefBuilder Href(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            throw new InvalidRichTextUrlException(url: url, paramName: nameof(url));
        }

        return new(uri);
    }

    public static HrefBuilder Href(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return new(url);
    }

    public static Href Href(string url, IRichTextNode text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Href(url).Text(text);
    }
}

public readonly struct RichTextBuilder
{
    private readonly ImmutableArray<IRichTextNode>.Builder _builder;

    public RichTextBuilder()
        : this(0)
    {
    }

    public RichTextBuilder(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _builder = ImmutableArray.CreateBuilder<IRichTextNode>(capacity);
    }

    public void Add(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Debug.Assert(_builder is not null, "RichTextBuilder must be initialized via a constructor.");
        _builder.Add(node);
    }

    public IRichTextNode Build()
    {
        Debug.Assert(_builder is not null, "RichTextBuilder must be initialized via a constructor.");
        if (_builder.Count == 0)
        {
            return RichText.Empty;
        }

        if (_builder.Count == 1)
        {
            var single = _builder[0];
            _builder.Clear();
            return single;
        }

        return new RichText
        {
            Items = _builder.DrainToImmutable(),
        };
    }
}

[InterpolatedStringHandler]
public readonly struct RichTextInterpolatedStringHandler
{
    private readonly RichTextBuilder _builder;

    public RichTextInterpolatedStringHandler(
        int literalLength,
        int formattedCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(literalLength);
        ArgumentOutOfRangeException.ThrowIfNegative(formattedCount);
        int segmentCountEstimate = formattedCount + (literalLength / 8);
        _builder = new(segmentCountEstimate);
    }

    public void AppendLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0)
        {
            return;
        }

        _builder.Add(new PlainText
        {
            Text = value,
        });
    }

    public void AppendFormatted(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        _builder.Add(new PlainText
        {
            Text = value,
        });
    }

    public void AppendFormatted(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _builder.Add(node);
    }

    public void AppendFormatted<T>(T value)
    {
        if (value is IRichTextNode node)
        {
            _builder.Add(node);
            return;
        }

        var text = value is IFormattable formattable
            ? formattable.ToString(format: null, CultureInfo.InvariantCulture)
            : value?.ToString();
        AppendFormatted(text);
    }

    public IRichTextNode Build() => _builder.Build();
}
