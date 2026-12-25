namespace Anton.Utilities.Trees;

public sealed class EnumerationContextNotFoundException(string name)
    : InvalidOperationException($"'{name}' wasn't added to the enumeration.")
{
    public string Name { get; } = name;
}

public sealed class NodeNotInPathException()
    : ArgumentException("The node isn't a part of the path.");
