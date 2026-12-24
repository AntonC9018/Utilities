using System.Collections.Immutable;
using System.Text.Json;

namespace Anton.Utilities.LayeredData;

public sealed class NameAlreadyRegisteredException(Type registeredType, string name)
    : InvalidOperationException($"{registeredType.Name} with name '{name}' has already been registered.")
{
    public Type RegisteredType { get; } = registeredType;
    public string Name { get; } = name;
}

public sealed class LayeredDataNotRegisteredException(Type type, string registrationMethod)
    : InvalidOperationException(
        $"Layered data of `{type.Name}` is not registered. Call `services.{registrationMethod}()`.")
{
    public Type Type { get; } = type;
    public string RegistrationMethod { get; } = registrationMethod;
}

public sealed class DuplicateNodeDataKeyException(NodeDataKey key, Type first, Type second)
    : InvalidOperationException(
        $"`{first.FullName}` and `{second.FullName}` both have the key '{key.Value}'. Set another one with `[LayeredData(Key = ...)]`.")
{
    public NodeDataKey Key { get; } = key;
    public Type First { get; } = first;
    public Type Second { get; } = second;
}

public sealed class DuplicateLayeredDataException(Type type)
    : InvalidOperationException($"`{type.FullName}` can be read in more than one way.")
{
    public Type Type { get; } = type;
}

public sealed class DuplicateHierarchyMemberException(Type root, string name)
    : InvalidOperationException(
        $"The open hierarchy `{root.Name}` has more than one type named '{name}', so its serialized form would be ambiguous.")
{
    public Type Root { get; } = root;
    public string Name { get; } = name;
}

public sealed class HierarchyMemberNotRegisteredException(Type root, Type type)
    : InvalidOperationException(
        $"`{type.FullName}` is not registered in the open hierarchy `{root.Name}`. Call the generated registration method of `{type.Assembly.GetName().Name}`.")
{
    public Type Root { get; } = root;
    public Type Type { get; } = type;
}

public sealed class LayeredItemKeyMissingException(Type type)
    : InvalidOperationException($"`{type.Name}` is in a list, so it needs a `[Key]`.")
{
    public Type Type { get; } = type;
}

public sealed class LayeredItemNullException(Type itemType)
    : InvalidOperationException($"A layered list of `{itemType.Name}` holds a null item.")
{
    public Type ItemType { get; } = itemType;
}

public sealed class DerivedLayeredValueException(Type declaredType, Type actualType)
    : InvalidOperationException(
        $"A `{actualType.FullName}` is used where layers merge `{declaredType.Name}`, so its own values would be lost. Put `[OpenHierarchy]` on an abstract base type.")
{
    public Type DeclaredType { get; } = declaredType;
    public Type ActualType { get; } = actualType;
}

public sealed class LayeredValueMissingException(Type configType, string propertyName)
    : InvalidOperationException($"No layer sets `{configType.Name}.{propertyName}`.")
{
    public Type ConfigType { get; } = configType;
    public string PropertyName { get; } = propertyName;
}

public sealed class LayeredDataValidationException(Type configType, ImmutableArray<string> failures)
    : InvalidOperationException($"`{configType.Name}` is not valid: {string.Join(separator: " ", failures)}")
{
    public Type ConfigType { get; } = configType;
    public ImmutableArray<string> Failures { get; } = failures;
}

public sealed class NoSerializedFormException(Type type)
    : NotSupportedException(
        $"`{type.FullName}` has no generated serialized form. Add a converter or a type info resolver for it with `ConfigureNodeDataJsonSerialization`.")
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

public sealed class NodeDataKeyNotFoundException(NodeDataKey key)
    : KeyNotFoundException($"No registered config has the key '{key.Value}'.")
{
    public NodeDataKey Key { get; } = key;
}

public sealed class EnumerationContextNotFoundException(string key)
    : KeyNotFoundException($"The enumeration has no context '{key}'.")
{
    public string Key { get; } = key;
}

public sealed class NodeNotChildException()
    : InvalidOperationException("This node is not a child");

public sealed class NullBasicOperationsValueException(Type targetType)
    : InvalidOperationException(
        $"The empty value of `{targetType.Name}` is supposed to be an actual object, not null.")
{
    public Type TargetType { get; } = targetType;
}

public sealed class NodeDataValueMissingException(Type valueType)
    : InvalidOperationException($"Node data of type `{valueType.Name}` does not exist!")
{
    public Type ValueType { get; } = valueType;
}

public sealed class NodeNotInPathException()
    : InvalidOperationException("Node not found in the path");

public sealed class NoMatchingConfigurationPathException(Type configType)
    : InvalidOperationException($"No matching path found for the current configuration (`{configType.Name}`).")
{
    public Type ConfigType { get; } = configType;
}

public sealed class MarkerConfigTypeMismatchException(Type expectedType, Type? actualType)
    : InvalidOperationException(FormatMessage(expectedType: expectedType, actualType: actualType))
{
    public Type ExpectedType { get; } = expectedType;
    public Type? ActualType { get; } = actualType;

    private static string FormatMessage(Type expectedType, Type? actualType)
    {
        if (actualType is null)
        {
            return $"Marker config type mismatch: expected `{expectedType.Name}`, got null.";
        }

        return $"Marker config type mismatch: expected `{expectedType.Name}`, got `{actualType.Name}`.";
    }
}
