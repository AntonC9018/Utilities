using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Finds everything that the project has to register.</summary>
internal sealed class ModuleAnalyzer : ITypeUses
{
    private static readonly ImmutableArray<string> Marks =
    [
        LayeredDataNames.LayeredData,
        LayeredDataNames.LayeredPart,
        LayeredDataNames.Built,
    ];

    private readonly Compilation _compilation;
    private readonly CancellationToken _cancellationToken;
    private readonly DiagnosticBag _diagnostics;
    private readonly KeyAnalyzer _keys;
    private readonly RoleAnalyzer _roles;

    private readonly Queue<INamedTypeSymbol> _pending = new();
    private readonly HashSet<INamedTypeSymbol> _seen = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, bool> _usable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _listItems = new(SymbolEqualityComparer.Default);
    private readonly List<ITypeSymbol> _orderedListItems = [];

    public ModuleAnalyzer(Compilation compilation, CancellationToken cancellationToken)
    {
        _compilation = compilation;
        _cancellationToken = cancellationToken;
        _diagnostics = new(compilation);
        _keys = new(compilation: compilation, diagnostics: _diagnostics);
        _roles = new(compilation: compilation, diagnostics: _diagnostics);
    }

    /// <summary>Returns null when the project has no layered data.</summary>
    public ModuleModel? Analyze()
    {
        var unordered = _compilation.Assembly.GlobalNamespace
            .AllTypes()
            .ToArray();
        // Most edits happen in projects without layered data, so this has to be quick.
        if (!unordered.Any(UsesLayeredData))
        {
            return null;
        }

        var allTypes = unordered
            .OrderBy(keySelector: x => x.ToDisplayString(), comparer: StringComparer.Ordinal)
            .ToArray();
        var hierarchies = new HierarchyAnalyzer(compilation: _compilation, diagnostics: _diagnostics);
        var roots = hierarchies.Roots(allTypes);
        var members = hierarchies.Members(allTypes);
        var handwrittenAnalyzer = new HandwrittenAnalyzer(compilation: _compilation, diagnostics: _diagnostics);
        var handwritten = handwrittenAnalyzer.Analyze(allTypes);
        var marked = allTypes
            .Where(IsMarked)
            .ToArray();

        string registrationMethod = RegistrationMethodName();
        var types = new LayeredTypes(
            compilation: _compilation,
            registrationMethod: registrationMethod,
            ownTypes: allTypes,
            handwritten: handwritten);
        var properties = new PropertyAnalyzer(
            compilation: _compilation,
            types: types,
            keys: _keys,
            diagnostics: _diagnostics,
            uses: this,
            cancellationToken: _cancellationToken);

        var configs = Configs(ownTypes: allTypes, types: types);
        ReportDuplicateNames(configs: configs, members: members);
        foreach (var type in allTypes)
        {
            ReportUnusedBuilt(type);
            ReportSeveralBuilt(type: type, types: types);
        }
        foreach (var type in marked.Concat(members.Select(x => x.Type))
            .Where(x => !LayeredTypes.IsImmutable(x)))
        {
            UseLayered(type);
        }
        foreach (var type in allTypes.Where(LayeredTypes.IsImmutable))
        {
            _roles.ReportUnused(type);
        }

        var layered = LayeredModels(types: types, properties: properties);
        // Items that only have a key are replaced whole, like immutable ones.
        var immutable = _orderedListItems
            .Where(x => !types.IsLayered(x))
            .Concat(
            roots.Concat(members.Select(x => x.Type))
                    .Where(LayeredTypes.IsImmutable))
            .Distinct(SymbolEqualityComparer.Default)
            .OfType<ITypeSymbol>()
            .ToImmutableArray();
        var keys = layered
            .Select(x => x.Type)
            .Concat(roots)
            .Concat(_orderedListItems.OfType<INamedTypeSymbol>())
            .Concat(members.Select(x => x.Type))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Where(x => types.IsOwn(x) || !types.HasRegisteredKey(x))
            .Select(_keys.Find)
            .OfType<KeyModel>()
            .ToImmutableArray();

        var built = BuiltModels(
            layered: layered,
            types: types,
            properties: properties);
        var json = new JsonAnalyzer(
            compilation: _compilation,
            types: types,
            layered: layered,
            diagnostics: _diagnostics,
            cancellationToken: _cancellationToken);
        var jsonForms = json.Analyze(layered
            .Select(x => x.Type)
            .Concat(roots)
            .Concat(members.Select(x => x.Type)));
        return new(
            Compilation: _compilation,
            LayeredTypes: types,
            RegistrationMethod: registrationMethod,
            Namespace: $"{LayeredDataNames.Namespace}.Generated.{Symbols.ToIdentifier(AssemblyName)}",
            Configs: configs,
            Types: layered,
            ImmutableTypes: immutable,
            Keys: keys,
            KeyedListItems: _orderedListItems.ToImmutableArray(),
            HierarchyRoots: roots,
            HierarchyMembers: members,
            Handwritten: handwritten,
            Built: built,
            JsonForms: jsonForms,
            Diagnostics: _diagnostics.ToImmutable());
    }

    public void UseLayered(INamedTypeSymbol type)
    {
        // Other projects register their own types.
        if (!type.ContainingAssembly.Is(_compilation.Assembly))
        {
            return;
        }

        if (!LayeredTypes.IsHierarchyRoot(type) && _seen.Add(type))
        {
            _pending.Enqueue(type);
        }
    }

    public void UseKeyedList(ITypeSymbol item)
    {
        if (!_listItems.Add(item))
        {
            return;
        }

        _orderedListItems.Add(item);
        if (item is INamedTypeSymbol named && !LayeredTypes.IsImmutable(named))
        {
            UseLayered(named);
        }
    }

    private static bool UsesLayeredData(INamedTypeSymbol type)
    {
        bool isMarked = type.GetAttributes().Any(x => IsRuntime(x.AttributeClass));
        if (isMarked || type.AllInterfaces.Any(IsRuntime))
        {
            return true;
        }

        if (LayeredTypes.HierarchyRootsOf(type).Any())
        {
            return true;
        }

        return false;
    }

    private static bool IsRuntime(INamedTypeSymbol? type)
    {
        return type?.ContainingNamespace?.ToDisplayString() == LayeredDataNames.Namespace;
    }

    /// <summary>Two types can't share a name in the serialized form.</summary>
    private void ReportDuplicateNames(
        ImmutableArray<ConfigModel> configs,
        ImmutableArray<HierarchyMemberModel> members)
    {
        var names = new Dictionary<string, INamedTypeSymbol>();
        foreach (var config in configs)
        {
            ReportDuplicateName(
                names: names,
                name: config.Key,
                type: config.Type);
        }

        foreach (var hierarchy in members.GroupBy<HierarchyMemberModel, INamedTypeSymbol>(
            keySelector: x => x.Root,
            comparer: SymbolEqualityComparer.Default))
        {
            names.Clear();
            foreach (var member in hierarchy)
            {
                ReportDuplicateName(
                    names: names,
                    name: member.Type.Name,
                    type: member.Type);
            }
        }
    }

    private void ReportDuplicateName(
        Dictionary<string, INamedTypeSymbol> names,
        string name,
        INamedTypeSymbol type)
    {
        if (!names.TryGetValue(key: name, value: out var other))
        {
            names.Add(key: name, value: type);
            return;
        }

        _diagnostics.ReportAt(
            descriptor: Diagnostics.DuplicateName,
            symbol: type,
            arguments: [type.ToDisplayString(), other.ToDisplayString(), name]);
    }

    private void ReportUnusedBuilt(INamedTypeSymbol type)
    {
        bool isReplaced = LayeredTypes.IsImmutable(type) || LayeredTypes.IsHierarchyRoot(type);
        if (!isReplaced || !type.HasAttribute(LayeredDataNames.Built))
        {
            return;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: "[Built] is for classes whose properties merge; remove it, or map the class with an IDataMapper");
    }

    private static bool IsInGeneric(INamedTypeSymbol type)
    {
        return type
            .SelfAndOuterTypes()
            .Any(x => x.IsGenericType);
    }

    private void ReportSeveralBuilt(INamedTypeSymbol type, LayeredTypes types)
    {
        bool isConfig = type.HasAttribute(LayeredDataNames.LayeredData);
        if (isConfig || types.HandwrittenBuiltOf(type).Length < 2)
        {
            return;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: "several mappers read it, so nothing says which one a property uses");
    }

    private static bool IsMarked(INamedTypeSymbol type)
    {
        return Marks.Any(type.HasAttribute);
    }

    private string AssemblyName => _compilation.AssemblyName ?? "Assembly";

    private string RegistrationMethodName()
    {
        var attribute = _compilation.Assembly.FindAttribute(LayeredDataNames.Module);
        if (attribute is null)
        {
            string lastPart = AssemblyName.Split('.').Last();
            string projectName = Symbols.ToIdentifier(lastPart);
            return $"Add{projectName}LayeredData";
        }

        string name = attribute.ConstructorValue() as string ?? "";
        string ret = $"Add{name}";
        if (name.Length > 0 && SyntaxFacts.IsValidIdentifier(ret))
        {
            return ret;
        }

        _diagnostics.ReportAssembly(
            descriptor: Diagnostics.ModuleName,
            attribute: attribute,
            argument: name);
        string identifier = Symbols.ToIdentifier(name);
        return $"Add{identifier}";
    }

    private ImmutableArray<ConfigModel> Configs(IEnumerable<INamedTypeSymbol> ownTypes, LayeredTypes types)
    {
        var ret = ImmutableArray.CreateBuilder<ConfigModel>();
        foreach (var type in ownTypes)
        {
            if (type.FindAttribute(LayeredDataNames.LayeredData) is not { } attribute)
            {
                continue;
            }

            if (!type.SelfAndOuterTypes().All(x => x.IsPartial(_cancellationToken)))
            {
                _diagnostics.Report(descriptor: Diagnostics.NotPartial, symbol: type);
                continue;
            }

            if (LayeredTypes.IsImmutable(type))
            {
                _diagnostics.Report(
                    descriptor: Diagnostics.UnsupportedType,
                    symbol: type,
                    arguments: "it is immutable, so its layers would only replace each other");
                continue;
            }

            if (!IsUsable(type))
            {
                continue;
            }

            ret.Add(new(
                Type: type,
                Key: attribute.NamedValue("Key") as string ?? type.Name,
                HandwrittenBuilt: HandwrittenBuilt(type: type, types: types)));
        }
        return ret.ToImmutable();
    }

    private ImmutableArray<INamedTypeSymbol> HandwrittenBuilt(
        INamedTypeSymbol type,
        LayeredTypes types)
    {
        // DataProvider<T> takes no other targets, so nothing has to be added to them.
        var targets = types.HandwrittenBuiltOf(type)
            .OfType<INamedTypeSymbol>()
            .Where(types.IsOwn)
            .Where(x => x.TypeKind == TypeKind.Class && !IsInGeneric(x));
        var ret = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
        foreach (var built in targets)
        {
            bool canBeRead = built.SelfAndOuterTypes()
                .All(x => x.IsPartial(_cancellationToken));
            if (!canBeRead)
            {
                _diagnostics.Report(descriptor: Diagnostics.NotPartial, symbol: built);
                continue;
            }
            ret.Add(built);
        }
        return ret.ToImmutable();
    }

    private ImmutableArray<LayeredTypeModel> LayeredModels(LayeredTypes types, PropertyAnalyzer properties)
    {
        var ret = ImmutableArray.CreateBuilder<LayeredTypeModel>();
        while (_pending.Count > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var type = _pending.Dequeue();
            _diagnostics.Owner = type;
            if (!IsUsable(type))
            {
                continue;
            }

            bool hasGeneratedBuilt = LayeredTypes.CanHaveBuilt(type) && types.HandwrittenBuiltOf(type).IsEmpty;
            var roles = _roles.Analyze(type: type, hasGeneratedBuilt: hasGeneratedBuilt);
            var constructor = Constructor(type);
            bool isCreated = roles.Empty is not null || types.HasHandwrittenOperations(type);
            if (constructor is null && !isCreated)
            {
                _diagnostics.Report(descriptor: Diagnostics.NoConstructor, symbol: type);
            }

            bool hasMerger = types.HasHandwrittenMerger(type);
            bool hasOperations = types.HasHandwrittenOperations(type);
            bool isHandwritten = hasMerger && hasOperations;
            bool isCollection = !isHandwritten && ReportCollection(type);
            bool hasOwnMerge = hasMerger || roles.Merge is not null;
            bool hasOwnCopy = hasOperations || roles.Copy is not null;
            bool isReplaced = hasOwnMerge && hasOwnCopy;
            var analyzer = isReplaced || isCollection ? SilentPropertyAnalyzer(types) : properties;
            var typeProperties = analyzer.Analyze(
                    type: type,
                    constructor: constructor,
                    isMerged: !hasOwnMerge);
            var model = new LayeredTypeModel(
                Type: type,
                IsHandwritten: isHandwritten,
                Properties: typeProperties,
                Roles: roles,
                Constructor: constructor);
            ret.Add(model);
        }
        _diagnostics.Owner = null;
        return ret.ToImmutable();
    }

    /// <summary>The generated operations only see properties, so the items would be lost.</summary>
    private bool ReportCollection(INamedTypeSymbol type)
    {
        bool isCollection = type.AllInterfaces.Any(x => x.SpecialType == SpecialType.System_Collections_IEnumerable);
        if (!isCollection)
        {
            return false;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: "it is a collection itself; keep the collection in a property, or put [Immutable] on the class");
        return true;
    }

    /// <summary>
    /// Handwritten operations can work with any property, and the generator doesn't know which
    /// other types they need. The built class can still use the properties.
    /// </summary>
    private PropertyAnalyzer SilentPropertyAnalyzer(LayeredTypes types)
    {
        var ignoredDiagnostics = new DiagnosticBag(_compilation);
        return new(
            compilation: _compilation,
            types: types,
            keys: _keys,
            diagnostics: ignoredDiagnostics,
            uses: new NoTypeUses(),
            cancellationToken: _cancellationToken);
    }

    private sealed class NoTypeUses : ITypeUses
    {
        public void UseLayered(INamedTypeSymbol type)
        {
        }

        public void UseKeyedList(ITypeSymbol item)
        {
        }
    }

    private bool IsUsable(INamedTypeSymbol type)
    {
        if (!_usable.TryGetValue(key: type, value: out bool ret))
        {
            ret = CheckUsable(type);
            _usable.Add(key: type, value: ret);
        }
        return ret;
    }

    private bool CheckUsable(INamedTypeSymbol type)
    {
        string? problem = null;
        if (type.TypeKind != TypeKind.Class || type.IsAbstract || type.IsStatic)
        {
            problem = "it has to be a class that isn't abstract or static";
        }
        else if (type.SelfAndOuterTypes().Any(x => x.IsGenericType))
        {
            problem = "it is generic; put [Immutable] on it to replace it whole";
        }
        else if (!_compilation.IsAccessible(type))
        {
            problem = "generated code can't access it; make it public or internal";
        }

        if (problem is null)
        {
            return true;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: problem);
        return false;
    }

    /// <summary>
    /// The constructor without parameters, or the one of a record, whose parameters are all
    /// properties.
    /// </summary>
    private static IMethodSymbol? Constructor(INamedTypeSymbol type)
    {
        var withoutParameters = type.InstanceConstructors.FirstOrDefault(x => x.Parameters.IsEmpty);
        if (withoutParameters is not null)
        {
            if (!type.CanLoseConstructor())
            {
                return withoutParameters;
            }

            return null;
        }

        if (!type.IsRecord)
        {
            return null;
        }

        foreach (var constructor in type.InstanceConstructors)
        {
            if (constructor.Parameters.All(x => IsPropertyName(type: type, name: x.Name)))
            {
                return constructor;
            }
        }
        return null;
    }

    private static bool IsPropertyName(INamedTypeSymbol type, string name)
    {
        return type.SelfAndBases()
            .SelectMany(x => x.GetMembers(name))
            .Any(x => x is IPropertySymbol);
    }

    private ImmutableArray<BuiltModel> BuiltModels(
        ImmutableArray<LayeredTypeModel> layered,
        LayeredTypes types,
        PropertyAnalyzer properties)
    {
        var analyzer = new BuiltAnalyzer(
            compilation: _compilation,
            properties: properties,
            diagnostics: _diagnostics,
            cancellationToken: _cancellationToken);
        var ret = ImmutableArray.CreateBuilder<BuiltModel>();
        foreach (var model in layered)
        {
            var type = model.Type;
            bool isHandwritten = !types.HandwrittenBuiltOf(type).IsEmpty;
            if (!isHandwritten && LayeredTypes.CanHaveBuilt(type))
            {
                // The types around a config are already checked.
                if (!type.HasAttribute(LayeredDataNames.LayeredData))
                {
                    ReportOuterTypes(type);
                }
                if (analyzer.Analyze(model) is { } built)
                {
                    ret.Add(built);
                }
                continue;
            }

            string reason = isHandwritten
                ? "the handwritten mapper has to do it itself"
                : $"'{type.Name}' has no built class; put [Built] on it";
            analyzer.ReportUnused(source: model, reason: reason);
        }
        return ret.ToImmutable();
    }

    private void ReportOuterTypes(INamedTypeSymbol type)
    {
        // The built class goes next to the config, so the types around both have to be partial.
        bool canAddBuilt = type
            .SelfAndOuterTypes()
            .Skip(1)
            .All(x => x.IsPartial(_cancellationToken));
        if (!canAddBuilt)
        {
            _diagnostics.Report(descriptor: Diagnostics.NotPartial, symbol: type);
        }
    }
}
