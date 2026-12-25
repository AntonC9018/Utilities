using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Which packages the project references. Code is only written for those.</summary>
internal sealed record Features(
    bool HasOperations,
    bool HasBuilding,
    bool HasLayers,
    bool HasScopedConfigs,
    bool HasLayersJson,
    bool HasServices)
{
    public bool IsEmpty => !HasOperations && !HasBuilding;

    /// <summary>Whether there is anything that a service collection could get.</summary>
    public bool HasRegistration => HasServices && (HasScopedConfigs || HasLayersJson);

    public static Features Of(Compilation compilation)
    {
        bool hasOperations = HasReferenced(RuntimeNames.GenerateOperations);
        bool hasBuilding = HasReferenced(RuntimeNames.Built);
        bool hasLayers = HasReferenced(RuntimeNames.LayeredData);
        bool hasScopedConfigs = HasReferenced(RuntimeNames.LayeredDataInterface);
        bool hasLayersJson = HasReferenced(RuntimeNames.LayeredJsonModule);
        bool hasServices = HasReferenced(RuntimeNames.ServiceCollection);
        return new(
            HasOperations: hasOperations,
            HasBuilding: hasBuilding,
            HasLayers: hasLayers,
            HasScopedConfigs: hasScopedConfigs,
            HasLayersJson: hasLayersJson,
            HasServices: hasServices);

        bool HasReferenced(string name)
        {
            return compilation.GetTypeByMetadataName(name) is { } type
                && !type.ContainingAssembly.Is(compilation.Assembly);
        }
    }
}
