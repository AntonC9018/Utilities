namespace Anton.Utilities.ScopedConfigs;

public sealed class NoMatchingConfigurationPathException(Type configType)
    : InvalidOperationException($"No matching path found for the current configuration (`{configType.Name}`).")
{
    public Type ConfigType { get; } = configType;
}

public sealed class MarkerConfigTypeMismatchException(Type expectedType, Type? actualType)
    : InvalidOperationException(
        $"Marker config type mismatch: expected `{expectedType.Name}`, got {(actualType is null ? "null" : $"`{actualType.Name}`")}.")
{
    public Type ExpectedType { get; } = expectedType;
    public Type? ActualType { get; } = actualType;
}
