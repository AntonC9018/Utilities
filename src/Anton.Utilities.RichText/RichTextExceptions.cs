namespace Anton.Utilities.RichText;

public sealed class InvalidRichTextUrlException : ArgumentException
{
    public InvalidRichTextUrlException(string url, string paramName)
        : base(
            message: $"The given url '{url}' must be a valid absolute URL.",
            paramName: paramName)
    {
        Url = url;
    }

    public string Url { get; }
}

public sealed class UnhandledRichTextNodeException(Type nodeType)
    : InvalidOperationException($"Unhandled rich text node type '{nodeType}'.")
{
    public Type NodeType { get; } = nodeType;
}

public sealed class VisitationContextKeyAlreadyAddedException(Key key)
    : InvalidOperationException($"Cannot add key '{key}' because it has already been added.")
{
    public Key Key { get; } = key;
}

public enum VisitationContextKeyOperation
{
    Get,
    Reset,
}

public sealed class VisitationContextKeyNotFoundException(
    Key key,
    VisitationContextKeyOperation operation)
    : InvalidOperationException(
        operation switch
        {
            VisitationContextKeyOperation.Get => $"Cannot get key '{key}' because it has not been added.",
            VisitationContextKeyOperation.Reset => $"Cannot reset key '{key}' because it has not been added.",
            _ => $"Cannot perform '{operation}' on key '{key}' because it has not been added.",
        })
{
    public Key Key { get; } = key;
    public VisitationContextKeyOperation Operation { get; } = operation;

    public static VisitationContextKeyNotFoundException CannotGet(Key key)
    {
        return new(key, VisitationContextKeyOperation.Get);
    }

    public static VisitationContextKeyNotFoundException CannotReset(Key key)
    {
        return new(key, VisitationContextKeyOperation.Reset);
    }
}
