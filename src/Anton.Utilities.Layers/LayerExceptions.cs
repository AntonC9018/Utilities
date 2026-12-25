namespace Anton.Utilities.Layers;

public sealed class NameAlreadyRegisteredException(Type registeredType, string name)
    : InvalidOperationException($"{registeredType.Name} with name '{name}' has already been registered.")
{
    public Type RegisteredType { get; } = registeredType;
    public string Name { get; } = name;
}

public sealed class DuplicateNodeDataKeyException(
    NodeDataKey key,
    Type first,
    Type second)
    : InvalidOperationException(
        $"`{first.FullName}` and `{second.FullName}` both have the key '{key.Value}'. Set another one with `[LayeredData(Key = ...)]`.")
{
    public NodeDataKey Key { get; } = key;
    public Type First { get; } = first;
    public Type Second { get; } = second;
}

public sealed class NodeDataKeyNotFoundException(NodeDataKey key)
    : KeyNotFoundException($"No registered config has the key '{key.Value}'.")
{
    public NodeDataKey Key { get; } = key;
}

public sealed class NodeNotChildException()
    : InvalidOperationException("The node isn't a child of this one.");

public sealed class UpdateServicesMissingException()
    : InvalidOperationException("An update needs services, but the value is constructed without them. Pass them to `ConstructValue`.");

public sealed class NotesReusedException(Type first, Type second)
    : InvalidOperationException(
        $"The notes already follow `{first.Name}`, so they can't follow `{second.Name}` too. Create new ones for each config.")
{
    public Type First { get; } = first;
    public Type Second { get; } = second;
}
