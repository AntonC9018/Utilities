namespace Anton.Utilities.BasicOperations;

public sealed class UnknownHierarchyTypeException(Type root, Type type)
    : InvalidOperationException(
        $"`{type.FullName}` isn't known in the open hierarchy `{root.Name}`. The project that declares it has to use the generator.")
{
    public Type Root { get; } = root;
    public Type Type { get; } = type;
}

public sealed class ItemKeyMissingException(Type type)
    : InvalidOperationException($"`{type.Name}` is in a list, so it needs a `[Key]`.")
{
    public Type Type { get; } = type;
}

public sealed class NullItemException(Type itemType)
    : InvalidOperationException($"A list of `{itemType.Name}` holds a null item.")
{
    public Type ItemType { get; } = itemType;
}

public sealed class DerivedValueException(Type declaredType, Type actualType)
    : InvalidOperationException(
        $"A `{actualType.FullName}` is used where `{declaredType.Name}` is merged, so its own values would be lost. Put `[OpenHierarchy]` on an abstract base type.")
{
    public Type DeclaredType { get; } = declaredType;
    public Type ActualType { get; } = actualType;
}

public sealed class PropertyNotResettableException(string path)
    : InvalidOperationException($"'{path}' always has a value, so it can't be reset.")
{
    public string Path { get; } = path;
}

public sealed class PropertyNotNullableException(string path)
    : InvalidOperationException($"'{path}' can't be null. Reset it to leave it unset.")
{
    public string Path { get; } = path;
}

public sealed class EmptyValueMissingException(Type type)
    : InvalidOperationException($"The empty value of `{type.Name}` is supposed to be an actual object, not null.")
{
    public Type Type { get; } = type;
}
