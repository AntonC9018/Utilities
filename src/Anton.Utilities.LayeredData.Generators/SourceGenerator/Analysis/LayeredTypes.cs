using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Answers what a type is to layered data, in this project or a referenced one.</summary>
internal sealed class LayeredTypes
{
    private readonly Compilation _compilation;
    private readonly string _registrationMethod;
    private readonly Dictionary<IAssemblySymbol, AttributeData?> _registrations = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _handwrittenMergers = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _handwrittenOperations = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _handwrittenKeys = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, ImmutableArray<ITypeSymbol>> _handwrittenBuilt = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _typesWithDerived = new(SymbolEqualityComparer.Default);

    public LayeredTypes(
        Compilation compilation,
        string registrationMethod,
        IEnumerable<INamedTypeSymbol> ownTypes,
        ImmutableArray<HandwrittenModel> handwritten)
    {
        _compilation = compilation;
        _registrationMethod = registrationMethod;
        foreach (var (service, _) in handwritten)
        {
            AddHandwritten(service);
        }

        foreach (var type in ownTypes)
        {
            _typesWithDerived.UnionWith(type.SelfAndBases().Skip(1));
        }
    }

    public Wrappers Wrappers { get; } = new();

    private void AddHandwritten(INamedTypeSymbol service)
    {
        var type = service.TypeArguments[0];
        var definition = service.OriginalDefinition;
        if (definition.HasMetadataName(LayeredDataNames.Merger))
        {
            _handwrittenMergers.Add(type);
        }
        else if (definition.HasMetadataName(LayeredDataNames.BasicOperations))
        {
            _handwrittenOperations.Add(type);
        }
        else if (definition.HasMetadataName(LayeredDataNames.KeyComparer))
        {
            _handwrittenKeys.Add(type);
        }
        else
        {
            var other = _handwrittenBuilt.TryGetValue(key: type, value: out var found) ? found : [];
            _handwrittenBuilt[type] = other.Add(service.TypeArguments[1]);
        }
    }

    public bool IsOwn(ITypeSymbol type) => type.ContainingAssembly.Is(_compilation.Assembly);

    /// <summary>Whether the project has a type that is derived from the class.</summary>
    public bool HasDerivedTypes(ITypeSymbol type) => _typesWithDerived.Contains(type);

    public bool HasHandwrittenMerger(ITypeSymbol type)
    {
        return _handwrittenMergers.Contains(type) || IsRegistered(type: type, argument: "Mergers");
    }

    public bool HasHandwrittenOperations(ITypeSymbol type)
    {
        return _handwrittenOperations.Contains(type) || IsRegistered(type: type, argument: "Operations");
    }

    /// <summary>
    /// Whether something already tells the items apart: a handwritten comparer, or any comparer of
    /// the project that declares the type.
    /// </summary>
    public bool HasRegisteredKey(ITypeSymbol type)
    {
        return _handwrittenKeys.Contains(type) || IsRegistered(type: type, argument: "KeyComparers");
    }

    public static bool IsHierarchyRoot(ITypeSymbol type) => type.HasAttribute(LayeredDataNames.OpenHierarchy);

    public static IEnumerable<INamedTypeSymbol> HierarchyRootsOf(INamedTypeSymbol type)
    {
        return type
            .BasesAndInterfaces()
            .Where(IsHierarchyRoot);
    }

    /// <summary>A type is also immutable when it is part of an immutable hierarchy.</summary>
    public static bool IsImmutable(ITypeSymbol type)
    {
        if (type.HasAttribute(LayeredDataNames.Immutable))
        {
            return true;
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (HierarchyRootsOf(named).Any(x => x.HasAttribute(LayeredDataNames.Immutable)))
        {
            return true;
        }

        return false;
    }

    /// <summary>Whether registered operations merge the type property by property.</summary>
    public bool IsLayered(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named || IsImmutable(named))
        {
            return false;
        }

        if (!IsOwn(named))
        {
            if (IsRegistered(type: named, argument: null))
            {
                return true;
            }

            return false;
        }

        if (IsHierarchyRoot(named))
        {
            return true;
        }

        if (named is { TypeKind: TypeKind.Class, IsAbstract: false })
        {
            return true;
        }

        return false;
    }

    /// <summary>The method that registers the operations of the type.</summary>
    public string RegistrationMethodOf(ITypeSymbol type)
    {
        if (type.ContainingAssembly is null || IsOwn(type))
        {
            return _registrationMethod;
        }

        var registration = RegistrationOf(type.ContainingAssembly);
        if (registration?.ConstructorValue() is string method)
        {
            return method;
        }
        return _registrationMethod;
    }

    /// <summary>Returns null when the type appears unchanged in built classes.</summary>
    public string? BuiltNameOf(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return null;
        }

        if (HandwrittenBuiltOf(named) is { IsEmpty: false } handwritten)
        {
            // A config can have several built classes, but as a part it has to have one.
            if (handwritten is [var single])
            {
                return single.FullName();
            }
            return null;
        }

        if (!CanHaveBuilt(named))
        {
            return null;
        }

        string name = GeneratedBuiltName(named);
        if (IsOwn(named))
        {
            return name;
        }

        bool exists = FindBuilt(named) is not null;
        if (exists)
        {
            return name;
        }
        return null;
    }

    /// <summary>What handwritten mappers of the project that declares the type create out of it.</summary>
    public ImmutableArray<ITypeSymbol> HandwrittenBuiltOf(INamedTypeSymbol type)
    {
        // A mapper that reads strings doesn't say that every string has a built form.
        if (type.IsFromSystem())
        {
            return [];
        }

        if (_handwrittenBuilt.TryGetValue(key: type, value: out var ret))
        {
            return ret;
        }

        if (IsOwn(type))
        {
            return [];
        }

        var mapped = RegisteredTypes(assembly: type.ContainingAssembly, argument: "Mapped");
        return mapped
            .Where((_, i) => i % 2 == 1 && mapped[i - 1].Is(type))
            .ToImmutableArray();
    }

    /// <summary>Whether the generator writes a built class when no mapper is handwritten.</summary>
    public static bool CanHaveBuilt(INamedTypeSymbol type)
    {
        bool isMarked = type.HasAttribute(LayeredDataNames.Built) || type.HasAttribute(LayeredDataNames.LayeredData);
        bool isPlainClass = type is { TypeKind: TypeKind.Class, IsAbstract: false };
        if (!isMarked || !isPlainClass)
        {
            return false;
        }

        if (IsImmutable(type))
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

    private bool IsRegistered(ITypeSymbol type, string? argument)
    {
        if (type.ContainingAssembly is not { } assembly || IsOwn(type))
        {
            return false;
        }

        var registered = RegisteredTypes(assembly: assembly, argument: argument);
        if (registered.Any(x => x.Is(type)))
        {
            return true;
        }

        return false;
    }

    /// <param name="argument">A property of the attribute. Null for the merged types.</param>
    private ImmutableArray<ITypeSymbol> RegisteredTypes(IAssemblySymbol assembly, string? argument)
    {
        if (RegistrationOf(assembly) is not { ConstructorArguments: [_, var merged] } registration)
        {
            return [];
        }

        var types = merged;
        if (argument is not null)
        {
            types = registration.NamedArguments
                .Where(x => x.Key == argument)
                .Select(x => x.Value)
                .FirstOrDefault();
        }

        if (types.Kind != TypedConstantKind.Array)
        {
            return [];
        }
        return types.Values
            .Select(x => x.Value)
            .OfType<ITypeSymbol>()
            .ToImmutableArray();
    }

    private AttributeData? RegistrationOf(IAssemblySymbol assembly)
    {
        if (!_registrations.TryGetValue(key: assembly, value: out var ret))
        {
            ret = assembly.FindAttribute(LayeredDataNames.Registration);
            _registrations.Add(key: assembly, value: ret);
        }
        return ret;
    }
}
