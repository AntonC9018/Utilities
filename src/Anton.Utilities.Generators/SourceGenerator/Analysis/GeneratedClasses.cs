using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>A class with operations that was generated in another project.</summary>
/// <param name="HasProperties">Whether it also has the properties of the type.</param>
internal sealed record OperationsReference(
    INamedTypeSymbol Class,
    bool HasKey,
    bool HasProperties);

/// <summary>Finds what the generator wrote in other projects.</summary>
internal sealed class GeneratedClasses(Compilation compilation)
{
    private readonly Dictionary<IAssemblySymbol, AssemblyClasses> _assemblies = new(SymbolEqualityComparer.Default);

    public OperationsReference? OperationsOf(ITypeSymbol type)
    {
        var classes = ClassesOf(type.ContainingAssembly);
        if (classes.Operations.TryGetValue(key: type, value: out var ret))
        {
            return ret;
        }
        return null;
    }

    public ImmutableArray<MapperModel> MappersOf(ITypeSymbol type)
    {
        var classes = ClassesOf(type.ContainingAssembly);
        if (classes.Mappers.TryGetValue(key: type, value: out var ret))
        {
            return ret;
        }
        return [];
    }

    private AssemblyClasses ClassesOf(IAssemblySymbol assembly)
    {
        if (!_assemblies.TryGetValue(key: assembly, value: out var ret))
        {
            ret = Find(assembly);
            _assemblies.Add(key: assembly, value: ret);
        }
        return ret;
    }

    private AssemblyClasses Find(IAssemblySymbol assembly)
    {
        var ret = new AssemblyClasses();
        foreach (var attribute in assembly.GetAttributes())
        {
            var types = attribute.ConstructorArguments
                .Select(x => x.Kind == TypedConstantKind.Type ? x.Value : null)
                .OfType<INamedTypeSymbol>()
                .ToArray();
            if (types.Length == 0 || !types.All(compilation.IsAccessible))
            {
                continue;
            }

            if (types is [var type, var operations] && Is(attribute: attribute, name: RuntimeNames.GeneratedOperations))
            {
                bool hasKey = attribute.NamedValue("HasKey") is true;
                bool hasProperties = operations.AllInterfaces.Any(x => x.OriginalDefinition.HasMetadataName(RuntimeNames.ObjectOperations));
                ret.Operations[type] = new(
                    Class: operations,
                    HasKey: hasKey,
                    HasProperties: hasProperties);
            }
            else if (types is [var source, var built, var mapper] && Is(attribute: attribute, name: RuntimeNames.GeneratedMapper))
            {
                var other = ret.Mappers.TryGetValue(key: source, value: out var found) ? found : [];
                ret.Mappers[source] = other.Add(new(Built: built, Mapper: mapper));
            }
        }
        return ret;
    }

    private static bool Is(AttributeData attribute, string name) => attribute.AttributeClass.HasMetadataName(name);

    private sealed class AssemblyClasses
    {
        public Dictionary<ITypeSymbol, OperationsReference> Operations { get; } = new(SymbolEqualityComparer.Default);
        public Dictionary<ITypeSymbol, ImmutableArray<MapperModel>> Mappers { get; } = new(SymbolEqualityComparer.Default);
    }
}
