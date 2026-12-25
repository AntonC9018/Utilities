using System.Collections.Immutable;

namespace Anton.Utilities.Building;

public sealed class RequiredValueMissingException(Type type, string propertyName)
    : InvalidOperationException($"Nothing sets `{type.Name}.{propertyName}`.")
{
    public Type Type { get; } = type;
    public string PropertyName { get; } = propertyName;
}

public sealed class InvalidValuesException(Type type, ImmutableArray<string> failures)
    : InvalidOperationException($"`{type.Name}` is not valid: {string.Join(separator: " ", failures)}")
{
    public Type Type { get; } = type;
    public ImmutableArray<string> Failures { get; } = failures;
}
