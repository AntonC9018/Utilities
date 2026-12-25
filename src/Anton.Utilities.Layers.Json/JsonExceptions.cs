using System.Text.Json;

namespace Anton.Utilities.Layers.Json;

public sealed class DuplicateHierarchyMemberException(Type root, string name)
    : InvalidOperationException(
        $"The open hierarchy `{root.Name}` has more than one type named '{name}', so its serialized form would be ambiguous.")
{
    public Type Root { get; } = root;
    public string Name { get; } = name;
}

public sealed class NoSerializedFormException(Type type)
    : NotSupportedException(
        $"`{type.FullName}` has no generated serialized form. Add a converter or a type info resolver for it to the JSON options.")
{
    public Type Type { get; } = type;
}

public sealed class InvalidConfigKeyException(string key)
    : JsonException(
        $"No registered config has the key '{key}'. Register the layered data of the project that declares it.")
{
    public string Key { get; } = key;
}

public sealed class UnexpectedLayerTokenException(JsonTokenType expected, JsonTokenType actual)
    : JsonException($"Expected {expected} in the serialized layers, but got {actual}.")
{
    public JsonTokenType Expected { get; } = expected;
    public JsonTokenType Actual { get; } = actual;
}
