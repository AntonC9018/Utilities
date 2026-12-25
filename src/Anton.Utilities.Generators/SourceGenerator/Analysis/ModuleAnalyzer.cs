using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Finds everything in the project that needs generated code.</summary>
internal sealed class ModuleAnalyzer : ITypeUses
{
    private static readonly ImmutableArray<string> OperationMarks =
    [
        RuntimeNames.LayeredData,
        RuntimeNames.GenerateOperations,
    ];

    private static readonly ImmutableArray<string> RuntimeNamespaces =
    [
        RuntimeNames.OperationsNamespace,
        RuntimeNames.BuildingNamespace,
        RuntimeNames.LayersNamespace,
        RuntimeNames.ScopedConfigsNamespace,
    ];

    private readonly Compilation _compilation;
    private readonly Features _features;
    private readonly CancellationToken _cancellationToken;
    private readonly DiagnosticBag _diagnostics;
    private readonly KeyAnalyzer _keys;
    private readonly RoleAnalyzer _roles;

    private readonly Queue<INamedTypeSymbol> _pending = new();
    private readonly HashSet<INamedTypeSymbol> _seen = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, bool> _usable = new(SymbolEqualityComparer.Default);

    private readonly HashSet<INamedTypeSymbol> _readBuilt = new(SymbolEqualityComparer.Default);

    // What the properties need besides the classes above, in a stable order.
    private readonly List<ITypeSymbol> _otherOperations = [];

    public ModuleAnalyzer(
        Compilation compilation,
        Features features,
        CancellationToken cancellationToken)
    {
        _compilation = compilation;
        _features = features;
        _cancellationToken = cancellationToken;
        _diagnostics = new(compilation);
        _keys = new(compilation: compilation, diagnostics: _diagnostics);
        _roles = new(compilation: compilation, diagnostics: _diagnostics);
    }

    /// <summary>Returns null when the project uses nothing of the packages.</summary>
    public ModuleModel? Analyze()
    {
        var unordered = _compilation.Assembly.GlobalNamespace
            .AllTypes()
            .ToArray();
        // Most edits happen in projects that use nothing of it, so this has to be quick.
        if (!unordered.Any(UsesPackages))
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
        var types = new LayeredTypes(
            compilation: _compilation,
            features: _features,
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
        foreach (var type in allTypes.Where(IsMarked)
            .Concat(members.Select(x => x.Type))
            .Concat(allTypes.Where(x => IsHandwritten(type: x, types: types)))
            .Where(x => !LayeredTypes.IsImmutable(x)))
        {
            UseLayered(type);
        }
        foreach (var type in allTypes.Where(LayeredTypes.IsImmutable))
        {
            _roles.ReportUnused(type);
        }

        var layered = LayeredModels(types: types, properties: properties);
        var operations = OperationsModels(
            layered: layered,
            roots: roots,
            members: members,
            handwritten: handwritten,
            types: types);
        var onlyBuilt = OnlyBuiltModels(
            ownTypes: allTypes,
            types: types,
            properties: properties);
        var built = BuiltModels(
            readable: layered.AddRange(onlyBuilt),
            types: types,
            properties: properties);
        ReportTakenNames(operations: operations, built: built);
        var jsonForms = JsonForms(
            types: types,
            layered: layered,
            roots: roots,
            members: members);
        var name = Name();
        string identifier = Symbols.ToIdentifier(AssemblyName);
        return new(
            Compilation: _compilation,
            Features: _features,
            LayeredTypes: types,
            Name: name,
            Namespace: $"Anton.Utilities.Generated.{identifier}",
            Configs: configs,
            Operations: operations,
            HierarchyMembers: members,
            Handwritten: handwritten,
            Built: built,
            JsonForms: jsonForms,
            Diagnostics: _diagnostics.ToImmutable());
    }

    public void UseLayered(INamedTypeSymbol type)
    {
        if (LayeredTypes.IsHierarchyRoot(type) || !type.ContainingAssembly.Is(_compilation.Assembly))
        {
            _otherOperations.Add(type);
            return;
        }

        if (_seen.Add(type))
        {
            _pending.Enqueue(type);
        }
    }

    public void UseKeyedList(ITypeSymbol item)
    {
        _otherOperations.Add(item);
        if (item is INamedTypeSymbol named && !LayeredTypes.IsImmutable(named))
        {
            UseLayered(named);
        }
    }

    /// <summary>Every type that gets a class with operations in this project.</summary>
    private ImmutableArray<OperationsModel> OperationsModels(
        ImmutableArray<LayeredTypeModel> layered,
        ImmutableArray<INamedTypeSymbol> roots,
        ImmutableArray<HierarchyMemberModel> members,
        ImmutableArray<HandwrittenModel> handwritten,
        LayeredTypes types)
    {
        var models = new Dictionary<ISymbol, LayeredTypeModel>(SymbolEqualityComparer.Default);
        foreach (var model in layered)
        {
            models.Add(key: model.Type, value: model);
        }

        var handwrittenFor = handwritten
            .Where(x => !x.Service.OriginalDefinition.HasMetadataName(RuntimeNames.DataMapper))
            .Select(x => x.Service.TypeArguments[0])
            .ToArray();
        var keyedMembers = members
            .Select(x => x.Type)
            .Where(x => LayeredTypes.IsImmutable(x) && _keys.Find(x) is not null);
        var others = _otherOperations.Where(x =>
        {
            // The project that declares the type can have its operations already.
            bool isDone = types.Referenced(x) is not null;
            return !isDone;
        });
        var candidates = layered
            .Select(x => (ITypeSymbol) x.Type)
            .Concat(roots)
            .Concat(handwrittenFor)
            .Concat(keyedMembers)
            .Concat(others)
            .Distinct<ITypeSymbol>(SymbolEqualityComparer.Default);

        var ret = ImmutableArray.CreateBuilder<OperationsModel>();
        foreach (var type in candidates)
        {
            _ = models.TryGetValue(key: type, value: out var model);
            if (model is null && NeedsModel(type))
            {
                continue;
            }

            var key = GeneratedKey(type: type, types: types);
            ret.Add(new(
                Type: type,
                Layered: model,
                Key: key));
        }
        return ret.ToImmutable();

        // The types of this project that merge property by property, but that something was
        // reported for.
        bool NeedsModel(ITypeSymbol type)
        {
            if (LayeredTypes.IsHierarchyRoot(type) || !types.IsOwn(type))
            {
                return false;
            }

            bool isLayered = types.IsLayered(type);
            return isLayered;
        }
    }

    private KeyModel? GeneratedKey(ITypeSymbol type, LayeredTypes types)
    {
        if (types.HasRegisteredKey(type) || type is not INamedTypeSymbol named)
        {
            return null;
        }

        var ret = _keys.Find(named);
        return ret;
    }

    private ImmutableArray<JsonForm> JsonForms(
        LayeredTypes types,
        ImmutableArray<LayeredTypeModel> layered,
        ImmutableArray<INamedTypeSymbol> roots,
        ImmutableArray<HierarchyMemberModel> members)
    {
        if (!_features.HasLayersJson)
        {
            return [];
        }

        var analyzer = new JsonAnalyzer(
            compilation: _compilation,
            types: types,
            layered: layered,
            diagnostics: _diagnostics,
            cancellationToken: _cancellationToken);
        return analyzer.Analyze(layered
            .Select(x => x.Type)
            .Concat(roots)
            .Concat(members.Select(x => x.Type)));
    }

    private void ReportTakenNames(ImmutableArray<OperationsModel> operations, ImmutableArray<BuiltModel> built)
    {
        var own = operations
            .Where(x => x.Type.ContainingAssembly.Is(_compilation.Assembly));
        foreach (var model in own)
        {
            var suffixes = GeneratedNames.Operations.AsEnumerable();
            if (model.Layered is not null)
            {
                suffixes = suffixes.Concat(GeneratedNames.Properties);
            }
            ReportTakenNames(type: model.Type, suffixes: suffixes);
        }
        foreach (var model in built)
        {
            ReportTakenNames(type: model.Source.Type, suffixes: GeneratedNames.Mapper);
        }
    }

    private void ReportTakenNames(ITypeSymbol type, IEnumerable<string> suffixes)
    {
        foreach (string suffix in suffixes)
        {
            string name = GeneratedNames.Of(type: type, suffix: suffix);
            var taken = type.ContainingNamespace
                .GetTypeMembers(name)
                .FirstOrDefault(x => x.Arity == 0);
            if (taken is not null)
            {
                _diagnostics.Report(
                    descriptor: Diagnostics.NameTaken,
                    symbol: taken,
                    arguments: type.Name);
            }
        }
    }

    private static bool UsesPackages(INamedTypeSymbol type)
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
        string? name = type?.ContainingNamespace?.ToDisplayString();
        return name is not null && RuntimeNamespaces.Contains(name);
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
            if (_features.HasLayersJson && config.Key == RuntimeNames.LayerNameProperty)
            {
                _diagnostics.ReportAt(
                    descriptor: Diagnostics.DuplicateName,
                    symbol: config.Type,
                    arguments:
                    [
                        config.Type.ToDisplayString(),
                        "the name of the layer",
                        config.Key,
                    ]);
            }
        }

        // Nothing else names the members of a hierarchy.
        if (!_features.HasLayersJson)
        {
            return;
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
        if (!isReplaced || !type.HasAttribute(RuntimeNames.Built))
        {
            return;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: "[Built] is for classes whose properties merge; remove it, or map the class with an IDataMapper");
    }

    private void ReportSeveralBuilt(INamedTypeSymbol type, LayeredTypes types)
    {
        bool canHaveSeveral = type.HasAttribute(RuntimeNames.LayeredData) || !types.IsOwn(type);
        if (canHaveSeveral || types.MappersOf(type).Length < 2)
        {
            return;
        }

        _diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: "several mappers read it, so nothing says which one a property uses");
    }

    /// <summary>Other projects can use such a type too, though nothing marks it.</summary>
    private static bool IsHandwritten(INamedTypeSymbol type, LayeredTypes types)
    {
        if (types.MergerOf(type) is null)
        {
            return false;
        }

        bool hasOperations = types.OperationsOf(type) is not null;
        return hasOperations;
    }

    private static bool IsMarked(INamedTypeSymbol type)
    {
        return OperationMarks.Any(type.HasAttribute);
    }

    private string AssemblyName => _compilation.AssemblyName ?? "Assembly";

    private const string ClassSuffix = "LayeredData";

    private ModuleName Name()
    {
        var attribute = _compilation.Assembly.FindAttribute(RuntimeNames.Module);
        if (attribute is null)
        {
            string lastPart = AssemblyName.Split('.').Last();
            string projectName = Symbols.ToIdentifier(lastPart);
            string projectClass = $"{projectName}{ClassSuffix}";
            return new(RegistrationMethod: $"Add{projectClass}", Class: projectClass);
        }

        string name = attribute.ConstructorValue() as string ?? "";
        bool isValid = name.Length > 0 && SyntaxFacts.IsValidIdentifier($"Add{name}");
        if (!isValid)
        {
            _diagnostics.ReportAssembly(
                descriptor: Diagnostics.ModuleName,
                attribute: attribute,
                argument: name);
        }

        string identifier = Symbols.ToIdentifier(name);
        string registrationMethod = $"Add{identifier}";
        string className = identifier.EndsWith(value: ClassSuffix, comparisonType: StringComparison.Ordinal) ? identifier : $"{identifier}{ClassSuffix}";
        return new(RegistrationMethod: registrationMethod, Class: className);
    }

    private ImmutableArray<ConfigModel> Configs(IEnumerable<INamedTypeSymbol> ownTypes, LayeredTypes types)
    {
        var ret = ImmutableArray.CreateBuilder<ConfigModel>();
        foreach (var type in ownTypes)
        {
            if (type.FindAttribute(RuntimeNames.LayeredData) is not { } attribute)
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

    private ImmutableArray<HandwrittenBuiltModel> HandwrittenBuilt(
        INamedTypeSymbol type,
        LayeredTypes types)
    {
        if (!_features.HasScopedConfigs)
        {
            return [];
        }

        var ret = ImmutableArray.CreateBuilder<HandwrittenBuiltModel>();
        foreach (var model in types.MappersOf(type))
        {
            // Nothing can be added to other targets, so only the mapper itself makes them.
            bool isOwnClass = types.IsOwn(model.Built) && model.Built.TypeKind == TypeKind.Class;
            if (!isOwnClass)
            {
                continue;
            }

            var built = (INamedTypeSymbol) model.Built;
            if (built.IsInGeneric())
            {
                continue;
            }

            bool canBeRead = built.SelfAndOuterTypes()
                .All(x => x.IsPartial(_cancellationToken));
            if (!canBeRead)
            {
                _diagnostics.Report(descriptor: Diagnostics.NotPartial, symbol: built);
                continue;
            }

            if (!_readBuilt.Add(built))
            {
                _diagnostics.Report(
                    descriptor: Diagnostics.UnsupportedType,
                    symbol: built,
                    arguments: "several configs are mapped to it, so nothing says which one to read");
                continue;
            }
            ret.Add(new(Type: built, Mapper: model.Mapper));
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

            var roles = Roles(type: type, types: types);
            var constructor = Constructor(type);
            bool hasMerger = types.MergerOf(type) is not null;
            bool hasOperations = types.OperationsOf(type) is not null;
            bool isCreated = roles.Empty is not null || hasOperations;
            if (constructor is null && !isCreated)
            {
                _diagnostics.Report(descriptor: Diagnostics.NoConstructor, symbol: type);
            }

            bool isHandwritten = hasMerger && hasOperations;
            bool isCollection = !isHandwritten && ReportCollection(type);
            bool hasOwnMerge = hasMerger || roles.Merge is not null;
            bool hasOwnCopy = hasOperations || roles.Copy is not null;
            bool isReplaced = hasOwnMerge && hasOwnCopy;
            var analyzer = isReplaced || isCollection ? SilentPropertyAnalyzer(types) : properties;
            var use = hasOwnMerge ? PropertyUse.Handwritten : PropertyUse.Merge;
            var typeProperties = analyzer.Analyze(
                type: type,
                constructor: constructor,
                use: use);
            ret.Add(new(
                Type: type,
                HasOperations: true,
                Properties: typeProperties,
                Roles: roles,
                Constructor: constructor));
        }
        _diagnostics.Owner = null;
        return ret.ToImmutable();
    }

    /// <summary>Classes that nothing merges, but that still get a built class.</summary>
    private ImmutableArray<LayeredTypeModel> OnlyBuiltModels(
        IEnumerable<INamedTypeSymbol> ownTypes,
        LayeredTypes types,
        PropertyAnalyzer properties)
    {
        var ret = ImmutableArray.CreateBuilder<LayeredTypeModel>();
        foreach (var type in ownTypes)
        {
            // What replaces each other whole is reported already.
            bool isReplaced = LayeredTypes.IsImmutable(type) || LayeredTypes.IsHierarchyRoot(type);
            bool isBuilt = type.HasAttribute(RuntimeNames.Built) && !isReplaced;
            if (!isBuilt || _seen.Contains(type))
            {
                continue;
            }

            if (!IsUsable(type) || !types.CanHaveBuilt(type))
            {
                continue;
            }
            _diagnostics.Owner = type;

            _roles.ReportUnusedOperations(type);
            var typeProperties = properties.Analyze(
                type: type,
                constructor: null,
                use: PropertyUse.Read);
            var roles = Roles(type: type, types: types);
            ret.Add(new(
                Type: type,
                HasOperations: false,
                Properties: typeProperties,
                Roles: roles,
                Constructor: null));
        }
        _diagnostics.Owner = null;
        return ret.ToImmutable();
    }

    private RoleMethods Roles(INamedTypeSymbol type, LayeredTypes types)
    {
        bool hasGeneratedBuilt = types.CanHaveBuilt(type) && types.MappersOf(type).IsEmpty;
        return _roles.Analyze(type: type, hasGeneratedBuilt: hasGeneratedBuilt);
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
        else if (type.IsInGeneric())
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
        ImmutableArray<LayeredTypeModel> readable,
        LayeredTypes types,
        PropertyAnalyzer properties)
    {
        var analyzer = new BuiltAnalyzer(
            compilation: _compilation,
            types: types,
            properties: properties,
            diagnostics: _diagnostics,
            cancellationToken: _cancellationToken);
        var ret = ImmutableArray.CreateBuilder<BuiltModel>();
        if (!_features.HasBuilding)
        {
            return [];
        }

        foreach (var model in readable)
        {
            var type = model.Type;
            bool isHandwritten = !types.MappersOf(type).IsEmpty;
            if (!isHandwritten && types.CanHaveBuilt(type))
            {
                // The types around a config are already checked.
                if (!type.HasAttribute(RuntimeNames.LayeredData))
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
