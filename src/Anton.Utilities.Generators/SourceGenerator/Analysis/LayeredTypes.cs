using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Answers how a type merges and is built, in this project or a referenced one.</summary>
internal sealed class LayeredTypes
{
    private readonly Compilation _compilation;
    private readonly Features _features;
    private readonly GeneratedClasses _generated;
    private readonly Dictionary<ITypeSymbol, HandwrittenModel> _mergers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, HandwrittenModel> _operations = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, HandwrittenModel> _keys = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, ImmutableArray<MapperModel>> _mappers = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _typesWithDerived = new(SymbolEqualityComparer.Default);

    public LayeredTypes(
        Compilation compilation,
        Features features,
        IEnumerable<INamedTypeSymbol> ownTypes,
        ImmutableArray<HandwrittenModel> handwritten)
    {
        _compilation = compilation;
        _features = features;
        _generated = new(compilation);
        foreach (var model in handwritten)
        {
            AddHandwritten(model);
        }

        foreach (var type in ownTypes)
        {
            _typesWithDerived.UnionWith(type.SelfAndBases().Skip(1));
        }
    }

    public Wrappers Wrappers { get; } = new();

    private void AddHandwritten(HandwrittenModel model)
    {
        var type = model.Service.TypeArguments[0];
        var definition = model.Service.OriginalDefinition;
        if (definition.HasMetadataName(RuntimeNames.Merger))
        {
            _mergers.Add(key: type, value: model);
        }
        else if (definition.HasMetadataName(RuntimeNames.BasicOperations))
        {
            _operations.Add(key: type, value: model);
        }
        else if (definition.HasMetadataName(RuntimeNames.KeyComparer))
        {
            _keys.Add(key: type, value: model);
        }
        else
        {
            var other = _mappers.TryGetValue(key: type, value: out var found) ? found : [];
            _mappers[type] = other.Add(new(Built: model.Service.TypeArguments[1], Mapper: model.Implementation));
        }
    }

    public bool IsOwn(ITypeSymbol type) => type.ContainingAssembly.Is(_compilation.Assembly);

    /// <summary>Whether the project has a type that is derived from the class.</summary>
    public bool HasDerivedTypes(ITypeSymbol type) => _typesWithDerived.Contains(type);

    public INamedTypeSymbol? MergerOf(ITypeSymbol type) => ImplementationOf(models: _mergers, type: type);
    public INamedTypeSymbol? OperationsOf(ITypeSymbol type) => ImplementationOf(models: _operations, type: type);
    public INamedTypeSymbol? KeyComparerOf(ITypeSymbol type) => ImplementationOf(models: _keys, type: type);

    private static INamedTypeSymbol? ImplementationOf(
        Dictionary<ITypeSymbol, HandwrittenModel> models,
        ITypeSymbol type)
    {
        if (models.TryGetValue(key: type, value: out var ret))
        {
            return ret.Implementation;
        }
        return null;
    }

    /// <summary>
    /// The generated class with the operations of a type, in the project that declares the type.
    /// Null when it isn't another project, or has none.
    /// </summary>
    public OperationsReference? Referenced(ITypeSymbol type)
    {
        if (type.ContainingAssembly is null || IsOwn(type))
        {
            return null;
        }

        var ret = _generated.OperationsOf(type);
        return ret;
    }

    /// <summary>
    /// Whether the merge or the copy of the type is handwritten, or another project has operations
    /// that aren't made of its properties.
    /// </summary>
    public bool HasHandwrittenOperations(ITypeSymbol type)
    {
        if (_mergers.ContainsKey(type) || _operations.ContainsKey(type))
        {
            return true;
        }

        if (IsLayered(type) || IsImmutable(type))
        {
            return false;
        }

        bool ret = Referenced(type) is not null;
        return ret;
    }

    /// <summary>
    /// Whether something already tells the items apart: a handwritten comparer, or the operations
    /// in the project that declares the type.
    /// </summary>
    public bool HasRegisteredKey(ITypeSymbol type)
    {
        return _keys.ContainsKey(type) || Referenced(type) is { HasKey: true };
    }

    public static bool IsHierarchyRoot(ITypeSymbol type) => type.HasAttribute(RuntimeNames.OpenHierarchy);

    public static IEnumerable<INamedTypeSymbol> HierarchyRootsOf(INamedTypeSymbol type)
    {
        return type
            .BasesAndInterfaces()
            .Where(IsHierarchyRoot);
    }

    /// <summary>A type is also immutable when it is part of an immutable hierarchy.</summary>
    public static bool IsImmutable(ITypeSymbol type)
    {
        if (type.HasAttribute(RuntimeNames.Immutable))
        {
            return true;
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (HierarchyRootsOf(named).Any(x => x.HasAttribute(RuntimeNames.Immutable)))
        {
            return true;
        }

        return false;
    }

    /// <summary>Whether the type merges property by property, or is the root of an open hierarchy.</summary>
    public bool IsLayered(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named || IsImmutable(named))
        {
            return false;
        }

        if (IsHierarchyRoot(named))
        {
            return true;
        }

        if (IsOwn(named))
        {
            bool isPlainClass = named is { TypeKind: TypeKind.Class, IsAbstract: false };
            if (isPlainClass && CanName(named))
            {
                return true;
            }
            return false;
        }

        bool hasProperties = Referenced(named) is { HasProperties: true };
        return hasProperties;
    }

    /// <summary>Whether generated classes can be written for the type.</summary>
    private bool CanName(INamedTypeSymbol type)
    {
        if (type.IsInGeneric() || !_compilation.IsAccessible(type))
        {
            return false;
        }
        return true;
    }

    /// <summary>What creates the built form of the type. Null when it appears unchanged.</summary>
    public MapperReference? MapperOf(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return null;
        }

        var mappers = MappersOf(named);
        if (!mappers.IsEmpty)
        {
            // A config can have several built classes, but as a part it has to have one.
            if (mappers is [var single])
            {
                return new(
                    BuiltName: single.Built.FullName(),
                    IsVisibleOutside: single.Built.IsVisibleOutside(),
                    Mapper: single.Mapper);
            }
            return null;
        }

        if (IsOwn(named) && CanHaveBuilt(named))
        {
            return new(
                BuiltName: GeneratedBuiltName(named),
                IsVisibleOutside: named.IsVisibleOutside(),
                Mapper: null);
        }
        return null;
    }

    /// <summary>
    /// The handwritten mappers of the project for its types, and any mappers of the projects that
    /// declare the other ones.
    /// </summary>
    public ImmutableArray<MapperModel> MappersOf(INamedTypeSymbol type)
    {
        // A mapper that reads strings doesn't say that every string has a built form.
        if (type.IsFromSystem())
        {
            return [];
        }

        if (_mappers.TryGetValue(key: type, value: out var ret))
        {
            return ret;
        }

        if (IsOwn(type))
        {
            return [];
        }
        return _generated.MappersOf(type);
    }

    /// <summary>Whether the generator writes a built class when no mapper is handwritten.</summary>
    public bool CanHaveBuilt(INamedTypeSymbol type)
    {
        bool isMarked = type.HasAttribute(RuntimeNames.Built) || type.HasAttribute(RuntimeNames.LayeredData);
        bool isPlainClass = type is { TypeKind: TypeKind.Class, IsAbstract: false };
        if (!_features.HasBuilding || !isMarked || !isPlainClass)
        {
            return false;
        }

        if (!CanName(type) || IsImmutable(type))
        {
            return false;
        }
        return true;
    }

    public static string BuiltIdentifier(INamedTypeSymbol type) => $"Built{type.Name}";

    public static string GeneratedBuiltName(INamedTypeSymbol type)
    {
        string fullName = type.FullName();
        int nameStart = fullName.LastIndexOf('.') + 1;
        return $"{fullName.Substring(startIndex: 0, length: nameStart)}{BuiltIdentifier(type)}";
    }

    /// <summary>The class with the name of the generated built class, when the source has one.</summary>
    public static INamedTypeSymbol? FindBuilt(INamedTypeSymbol type)
    {
        INamespaceOrTypeSymbol container = type.ContainingNamespace;
        if (type.ContainingType is { } outer)
        {
            container = outer;
        }
        return container
            .GetTypeMembers(BuiltIdentifier(type))
            .FirstOrDefault(x => x.Arity == 0);
    }
}
