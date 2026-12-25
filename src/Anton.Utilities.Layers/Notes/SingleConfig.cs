namespace Anton.Utilities.Layers;

/// <summary>Paths don't say which config they start at, so notes can only follow one.</summary>
internal sealed class SingleConfig
{
    private Type? _type;

    public void Check(Type type)
    {
        _type ??= type;
        if (_type != type)
        {
            throw new NotesReusedException(first: _type, second: type);
        }
    }
}
