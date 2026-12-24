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
    private readonly Dictionary<ITypeSymbol, INamedTypeSymbol> _handwrittenBuilt = new(SymbolEqualityComparer.Default);

    public LayeredTypes(
        Compilation compilation,
        string registrationMethod,
        ImmutableArray<HandwrittenModel> handwritten)
    {
        _compilation = compilation;
        _registrationMethod = registrationMethod;
        foreach (var (service, _) in handwritten)
        {
            AddHandwritten(service);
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
        else if (service.TypeArguments[1] is INamedTypeSymbol built)
        {
            _handwrittenBuilt[type] = built;
        }
    }

    public bool IsOwn(ITypeSymbol type) => type.ContainingAssembly.Is(_compilation.Assembly);
    public bool HasHandwrittenMerger(ITypeSymbol type) => _handwrittenMergers.Contains(type);
    public bool HasHandwrittenOperations(ITypeSymbol type) => _handwrittenOperations.Contains(type);
    public bool HasHandwrittenKey(ITypeSymbol type) => _handwrittenKeys.Contains(type);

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
            if (RegisteredTypes(named.ContainingAssembly).Any(x => x.Is(named)))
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
        if (type is not INamedTypeSymbol || IsOwn(type))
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

        if (_handwrittenBuilt.TryGetValue(key: named, value: out var handwritten))
        {
            return handwritten.FullName();
        }

        bool isMarked = named.HasAttribute(LayeredDataNames.Built) || named.HasAttribute(LayeredDataNames.LayeredData);
        if (!isMarked)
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

    private IEnumerable<ITypeSymbol> RegisteredTypes(IAssemblySymbol assembly)
    {
        if (RegistrationOf(assembly) is not { ConstructorArguments: [_, { Kind: TypedConstantKind.Array } types] })
        {
            return [];
        }
        return types.Values
            .Select(x => x.Value)
            .OfType<ITypeSymbol>();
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
