using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// Where the classes go that are generated for a type. Those of the project's own types are next
/// to them and as visible. The project can't add to the namespaces of other types, so the classes
/// for these stay inside it.
/// </summary>
internal sealed class ClassNames(ModuleModel module)
{
    private readonly Dictionary<string, Naming> _namespaces = [];

    public string? Namespace(ITypeSymbol type)
    {
        if (!module.LayeredTypes.IsOwn(type))
        {
            return module.Namespace;
        }

        string? declared = EmissionContext.DeclaredNamespace(type.ContainingNamespace);
        return declared;
    }

    public string Accessibility(ITypeSymbol type)
    {
        bool isPublic = module.LayeredTypes.IsOwn(type) && type.IsVisibleOutside();
        if (isPublic)
        {
            return "public";
        }
        return "internal";
    }

    public string Name(ITypeSymbol type, string suffix)
    {
        string key = Namespace(type) ?? "";
        if (!_namespaces.TryGetValue(key: key, value: out var naming))
        {
            naming = new();
            _namespaces.Add(key: key, value: naming);
        }
        return $"{naming.Of(type)}{suffix}";
    }

    public string FullName(ITypeSymbol type, string suffix)
    {
        string name = Name(type: type, suffix: suffix);
        if (Namespace(type) is { } namespaceName)
        {
            return $"global::{namespaceName}.{name}";
        }
        return $"global::{name}";
    }
}
