using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Finds every type that can be a part of a serialized layer.</summary>
internal sealed class JsonAnalyzer(
    Compilation compilation,
    LayeredTypes types,
    ImmutableArray<LayeredTypeModel> layered,
    DiagnosticBag diagnostics,
    CancellationToken cancellationToken)
{
    private const string ConverterAttribute = RuntimeNames.JsonNamespace + ".JsonConverterAttribute";
    private const string ConstructorAttribute = RuntimeNames.JsonNamespace + ".JsonConstructorAttribute";
    private const string IgnoreAttribute = RuntimeNames.JsonNamespace + ".JsonIgnoreAttribute";
    private const string IncludeAttribute = RuntimeNames.JsonNamespace + ".JsonIncludeAttribute";
    private const string NameAttribute = RuntimeNames.JsonNamespace + ".JsonPropertyNameAttribute";
    private const string OrderAttribute = RuntimeNames.JsonNamespace + ".JsonPropertyOrderAttribute";
    private const string EnumConverter = RuntimeNames.JsonNamespace + ".JsonStringEnumConverter";
    private const string RequiredAttribute = RuntimeNames.JsonNamespace + ".JsonRequiredAttribute";

    private static readonly ImmutableArray<string> SupportedAttributes =
    [
        ConverterAttribute,
        ConstructorAttribute,
        IgnoreAttribute,
        IncludeAttribute,
        NameAttribute,
        OrderAttribute,
        RequiredAttribute,
        RuntimeNames.JsonNamespace + ".JsonStringEnumMemberNameAttribute",
    ];

    private readonly Dictionary<ISymbol, LayeredTypeModel> _layered = layered.ToDictionary<LayeredTypeModel, ISymbol, LayeredTypeModel>(
        keySelector: x => x.Type,
        elementSelector: x => x,
        comparer: SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _seen = new(SymbolEqualityComparer.Default);
    private readonly Queue<ITypeSymbol> _pending = new();
    private readonly HashSet<ISymbol> _expanding = new(SymbolEqualityComparer.Default);

    // What isn't here can be reported already, for how it merges.
    private readonly HashSet<ITypeSymbol> _replaced = new(SymbolEqualityComparer.Default);

    public ImmutableArray<JsonForm> Analyze(IEnumerable<ITypeSymbol> seeds)
    {
        foreach (var seed in seeds)
        {
            Use(seed);
        }

        var ret = ImmutableArray.CreateBuilder<JsonForm>();
        while (_pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var form = FormOf(_pending.Dequeue());
            ret.Add(form);
        }
        return ret.ToImmutable();
    }

    private void Use(ITypeSymbol type)
    {
        bool hasName = type.TypeKind
            is not TypeKind.TypeParameter
            and not TypeKind.Pointer
            and not TypeKind.FunctionPointer
            and not TypeKind.Dynamic;
        bool isWhole = hasName && !type.IsIncomplete();
        bool isUsable = isWhole && !type.IsRefLikeType;
        if (!isUsable || !compilation.IsAccessible(type))
        {
            return;
        }

        if (_seen.Add(type))
        {
            _pending.Enqueue(type);
        }
    }

    private JsonForm FormOf(ITypeSymbol type)
    {
        bool isReplaced = _replaced.Contains(type);
        if (type.TryGetNullableValue(out var value))
        {
            UsePart(type: value, isReplaced: isReplaced);
            return new JsonNullableForm(Type: type, Value: value);
        }

        if (FindConverter(type) is { } converter)
        {
            return new JsonConverterForm(Type: type, Converter: converter);
        }

        if (type.IsExpanding())
        {
            ReportExpanding(type);
            return new JsonOptionsForm(type);
        }

        if (JsonScalars.FindConverter(type) is { } scalar)
        {
            return new JsonScalarForm(Type: type, Converter: scalar);
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return new JsonEnumForm(type);
        }

        if (types.Wrappers.Find(type) is { } wrapper)
        {
            UsePart(type: wrapper.Value, isReplaced: isReplaced);
            return new JsonWrapperForm(Type: type, Wrapper: wrapper);
        }

        if (Collections.Find(type) is { } collection)
        {
            return CollectionForm(
                type: type,
                collection: collection,
                isReplaced: isReplaced);
        }

        bool isObject = type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface }
            && !type.IsFromSystem();
        if (isObject)
        {
            return ObjectForm((INamedTypeSymbol) type);
        }
        return new JsonOptionsForm(type);
    }

    /// <summary>What is inside a value that is replaced whole is replaced with it.</summary>
    private void UsePart(ITypeSymbol type, bool isReplaced)
    {
        if (isReplaced)
        {
            _replaced.Add(type);
        }
        Use(type);
    }

    private void ReportExpanding(ITypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        if (_expanding.Add(definition))
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedType,
                symbol: definition,
                arguments: "it contains ever deeper types of itself; put [JsonConverter] on it");
        }
    }

    private JsonForm CollectionForm(
        ITypeSymbol type,
        CollectionModel collection,
        bool isReplaced)
    {
        if (collection.Kind == CollectionKind.Unsupported)
        {
            return new JsonOptionsForm(type);
        }

        UsePart(type: collection.Item, isReplaced: isReplaced);
        if (collection.DictionaryKey is { } key)
        {
            UsePart(type: key, isReplaced: isReplaced);
        }
        return new JsonCollectionForm(Type: type, Collection: collection);
    }

    private JsonForm ObjectForm(INamedTypeSymbol type)
    {
        bool isOwn = types.IsOwn(type);
        var constructor = ConstructorOf(type: type, isOwn: isOwn);
        var properties = ImmutableArray.CreateBuilder<JsonPropertyModel>();
        bool isSupported = HasOnlySupportedAttributes(symbol: type, type: type);
        var unsetForms = UnsetFormsOf(type);
        var symbols = PropertiesOf(type);
        foreach (var symbol in symbols)
        {
            // Every attribute counts, also when the property is left out.
            bool isPropertySupported = HasOnlySupportedAttributes(symbol: symbol, type: type);
            isSupported = isSupported && isPropertySupported;
            if (TryCreateProperty(
                    symbol: symbol,
                    constructor: constructor,
                    isOwn: isOwn,
                    unsetForms: unsetForms,
                    ret: out var property))
            {
                isSupported = isSupported && (!property.IsSet || CanBeSet(symbol));
                properties.Add(property);
            }
        }

        // Leaving something out silently would lose data.
        bool isReplaced = IsReplaced(type);
        string? unsaved = UnsavedStateOf(type: type, properties: properties);
        ReportLostValues(
            type: type,
            constructor: constructor,
            isReplaced: isReplaced,
            unsaved: unsaved);
        ReportDuplicateNames(properties);
        if (!isSupported || unsaved is not null)
        {
            return new JsonOptionsForm(type);
        }

        // The serializer looks up the type even when the property has a converter of its own.
        foreach (var property in properties)
        {
            bool isPropertyReplaced = isReplaced || property.Symbol.HasAttribute(RuntimeNames.Immutable);
            UsePart(type: property.Symbol.Type, isReplaced: isPropertyReplaced);
        }
        if (constructor is not null)
        {
            foreach (var parameter in constructor.Parameters)
            {
                Use(parameter.Type);
            }
        }
        return new JsonObjectForm(
            Type: type,
            Constructor: constructor,
            Properties: properties.ToImmutable());
    }

    private bool IsReplaced(INamedTypeSymbol type)
    {
        if (type.IsValueType || LayeredTypes.IsImmutable(type))
        {
            return true;
        }

        bool isPartOfReplaced = _replaced.Contains(type);
        return isPartOfReplaced;
    }

    private string? UnsavedStateOf(INamedTypeSymbol type, IEnumerable<JsonPropertyModel> properties)
    {
        // What a merged class can't keep is an error already, and what isn't created isn't saved.
        if (type.IsAbstract || _layered.ContainsKey(type))
        {
            return null;
        }

        var saved = properties
            .Select(x => x.Symbol)
            .ToArray();
        if (saved.FirstOrDefault(HasObsoleteError) is { } obsolete)
        {
            return $"using '{obsolete.Name}' is an error, because it is obsolete; make that a warning, or put [JsonIgnore] on it";
        }

        string? ret = UnsavedState.Find(type: type, saved: saved);
        return ret;
    }

    private static bool HasObsoleteError(IPropertySymbol property)
    {
        ISymbol?[] symbols =
        [
            property,
            property.GetMethod,
            property.SetMethod,
        ];
        return symbols.Any(x => x?.IsObsoleteError() == true);
    }

    private void ReportDuplicateNames(IEnumerable<JsonPropertyModel> properties)
    {
        var names = new Dictionary<string, IPropertySymbol>();
        foreach (var property in properties)
        {
            string name = property.SerializedName ?? property.Symbol.Name;
            if (!names.TryGetValue(key: name, value: out var other))
            {
                names.Add(key: name, value: property.Symbol);
                continue;
            }

            diagnostics.ReportAt(
                descriptor: Diagnostics.DuplicateName,
                symbol: property.Symbol,
                arguments:
                [
                    DiagnosticBag.DisplayName(property.Symbol),
                    DiagnosticBag.DisplayName(other),
                    name,
                ]);
        }
    }

    private Dictionary<ISymbol, UnsetForm> UnsetFormsOf(INamedTypeSymbol type)
    {
        var ret = new Dictionary<ISymbol, UnsetForm>(SymbolEqualityComparer.Default);
        if (_layered.TryGetValue(key: type, value: out var model))
        {
            foreach (var property in model.Properties)
            {
                ret.Add(key: property.Symbol, value: property.Unset);
            }
        }
        return ret;
    }

    /// <summary>Such objects look fine until the application starts the next time.</summary>
    private void ReportLostValues(
        INamedTypeSymbol type,
        IMethodSymbol? constructor,
        bool isReplaced,
        string? unsaved)
    {
        bool hasEmpty = _layered.TryGetValue(key: type, value: out var model) && model.Roles.Empty is not null;
        if (!hasEmpty && !isReplaced)
        {
            return;
        }

        // The registered types of a hierarchy are saved with their names.
        var roots = LayeredTypes.HierarchyRootsOf(type);
        bool isInHierarchy = LayeredTypes.IsHierarchyRoot(type) || roots.Any();
        string? problem = unsaved;
        if (type.IsAbstract)
        {
            if (!isInHierarchy)
            {
                problem = "nothing says which type to create; put [OpenHierarchy] on it";
            }
        }
        else if (constructor is null)
        {
            problem = "it needs a constructor without parameters, or one whose parameters match its properties";
        }
        else if (!isInHierarchy && types.HasDerivedTypes(type))
        {
            problem = "what its derived types add is lost; put [OpenHierarchy] on an abstract base, or seal it";
        }

        if (problem is not null && types.IsOwn(type))
        {
            diagnostics.Report(
                descriptor: Diagnostics.NotReadable,
                symbol: type,
                arguments: problem);
        }
    }

    private List<IPropertySymbol> PropertiesOf(INamedTypeSymbol type)
    {
        var ret = new List<IPropertySymbol>();
        var declaring = type.SelfAndBases().Reverse();
        if (type.TypeKind == TypeKind.Interface)
        {
            declaring = type.AllInterfaces.Add(type);
        }

        foreach (var symbol in declaring.SelectMany(x => x.GetMembers())
            .OfType<IPropertySymbol>())
        {
            bool isPublic = symbol is
            {
                IsStatic: false,
                IsIndexer: false,
                DeclaredAccessibility: Accessibility.Public,
                GetMethod: not null,
            };
            if (isPublic && compilation.IsAccessible(symbol.GetMethod!))
            {
                // A derived class can override or hide a property.
                ret.RemoveAll(x => x.Name == symbol.Name);
                ret.Add(symbol);
            }
        }
        return ret;
    }

    private static bool TryCreateProperty(
        IPropertySymbol symbol,
        IMethodSymbol? constructor,
        bool isOwn,
        Dictionary<ISymbol, UnsetForm> unsetForms,
        out JsonPropertyModel ret)
    {
        ret = null!;
        string? ignoreCondition = IgnoreConditionOf(symbol);
        var parameter = constructor?.Parameters.FirstOrDefault(x => Matches(parameter: x, property: symbol));
        bool isInConstructor = parameter is not null;
        bool includesPrivate = isOwn || symbol.HasAttribute(IncludeAttribute);
        bool isSet = symbol.SetMethod is { } setter
            && (setter.DeclaredAccessibility == Accessibility.Public || includesPrivate);
        bool isIgnored = ignoreCondition == "Always" || (!isSet && !isInConstructor);
        if (isIgnored)
        {
            return false;
        }

        bool isRequired = symbol.IsRequired || symbol.HasAttribute(RequiredAttribute);
        var name = symbol.FindAttribute(NameAttribute);
        var order = symbol.FindAttribute(OrderAttribute);
        var converter = FindConverter(symbol);
        UnsetForm? unset = unsetForms.TryGetValue(key: symbol, value: out var found) ? found : null;
        ret = new(
            Symbol: symbol,
            Parameter: parameter,
            IsSet: isSet && !isInConstructor,
            IsRequired: isRequired,
            Unset: unset,
            Collection: Collections.Find(symbol.Type),
            SerializedName: name?.ConstructorValue() as string,
            Order: order?.ConstructorValue() as int?,
            IgnoreCondition: ignoreCondition,
            Converter: converter);
        return true;
    }

    private bool CanBeSet(IPropertySymbol symbol)
    {
        return compilation.IsSettable(symbol) || !symbol.ContainingType.IsGenericType;
    }

    private static string? IgnoreConditionOf(IPropertySymbol property)
    {
        if (property.FindAttribute(IgnoreAttribute) is not { } attribute)
        {
            return null;
        }

        var condition = attribute.NamedArguments
            .Where(x => x.Key == "Condition")
            .Select(x => x.Value)
            .FirstOrDefault();
        if (condition.Type is not INamedTypeSymbol type)
        {
            return "Always";
        }
        return type
            .GetMembers()
            .OfType<IFieldSymbol>()
            .FirstOrDefault(x => x.HasConstantValue && Equals(objA: x.ConstantValue, objB: condition.Value))
            ?.Name;
    }

    private static INamedTypeSymbol? FindConverter(ISymbol symbol)
    {
        var ret = symbol.FindAttribute(ConverterAttribute)
            ?.ConstructorValue() as INamedTypeSymbol;

        // Every enum is saved by name anyway, and this one would need reflection.
        if (ret?.HasMetadataName(EnumConverter) == true)
        {
            return null;
        }
        return ret;
    }

    private bool HasOnlySupportedAttributes(ISymbol symbol, INamedTypeSymbol type)
    {
        bool ret = true;
        foreach (var attribute in symbol.GetAttributes())
        {
            var attributeType = attribute.AttributeClass;
            bool isJson = attributeType?.ContainingNamespace?.ToDisplayString() == RuntimeNames.JsonNamespace;
            bool isSupported = SupportedAttributes.Any(attributeType.HasMetadataName) && HasUsableConverter(symbol);
            if (!isJson || isSupported)
            {
                continue;
            }

            ret = false;
            string name = attributeType!.Name.Replace(oldValue: "Attribute", newValue: "");
            ISymbol reported = symbol.ContainingAssembly.Is(compilation.Assembly) ? symbol : type;
            diagnostics.ReportAt(
                descriptor: Diagnostics.JsonAttribute,
                symbol: reported,
                arguments: [name, DiagnosticBag.DisplayName(symbol)]);
        }
        return ret;
    }

    private bool HasUsableConverter(ISymbol symbol)
    {
        if (FindConverter(symbol) is not { } converter)
        {
            return true;
        }

        if (!compilation.IsAccessible(converter))
        {
            return false;
        }

        var constructor = converter.InstanceConstructors.FirstOrDefault(x => x.Parameters.IsEmpty);
        if (constructor is null || !compilation.IsAccessible(constructor))
        {
            return false;
        }
        return true;
    }

    private IMethodSymbol? ConstructorOf(INamedTypeSymbol type, bool isOwn)
    {
        if (type.IsAbstract)
        {
            return null;
        }

        var marked = type.InstanceConstructors.FirstOrDefault(x => x.HasAttribute(ConstructorAttribute));
        if (marked is not null)
        {
            var usable = UsableOrNull(constructor: marked, usesPrivate: true);
            if (usable is not null)
            {
                return usable;
            }

            return null;
        }

        if (type.CanLoseConstructor())
        {
            return null;
        }

        var withoutParameters = type.InstanceConstructors.FirstOrDefault(x => x.Parameters.IsEmpty);
        var withProperties = ConstructorWithProperties(type);
        bool needsParameters = withoutParameters is null || HasPropertiesOnlyForConstructor(type, withProperties);
        if (needsParameters)
        {
            return withProperties;
        }

        var result = UsableOrNull(constructor: withoutParameters!, usesPrivate: isOwn);
        if (result is not null)
        {
            return result;
        }

        return null;
    }

    private IMethodSymbol? UsableOrNull(IMethodSymbol constructor, bool usesPrivate)
    {
        // Accessors can't reach members of generic classes.
        bool hasAccessor = usesPrivate && !constructor.ContainingType.IsGenericType;
        if (hasAccessor || compilation.IsAccessible(constructor))
        {
            return constructor;
        }
        return null;
    }

    /// <summary>The value of a property without a setter would be lost otherwise.</summary>
    private bool HasPropertiesOnlyForConstructor(INamedTypeSymbol type, IMethodSymbol? constructor)
    {
        bool isStructWithConstructor = type.IsValueType && constructor is not null;
        return isStructWithConstructor
            && PropertiesOf(type)
                .Where(x => x.SetMethod is null)
                .Any(x => IsParameter(property: x, constructor: constructor!));
    }

    private IMethodSymbol? ConstructorWithProperties(INamedTypeSymbol type)
    {
        var properties = PropertiesOf(type);
        var candidates = type.InstanceConstructors
            .Where(x => !x.Parameters.IsEmpty && compilation.IsAccessible(x))
            .Where(x => x.Parameters.All(IsProperty))
            .ToArray();
        if (candidates is [var ret])
        {
            return ret;
        }
        return null;

        bool IsProperty(IParameterSymbol parameter)
        {
            return properties.Any(x => Matches(parameter: parameter, property: x));
        }
    }

    private static bool IsParameter(IPropertySymbol property, IMethodSymbol constructor)
    {
        return constructor.Parameters.Any(x => Matches(parameter: x, property: property));
    }

    private static bool Matches(IParameterSymbol parameter, IPropertySymbol property)
    {
        return string.Equals(a: parameter.Name, b: property.Name, comparisonType: StringComparison.OrdinalIgnoreCase)
            && parameter.Type.Is(property.Type);
    }
}
