using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Finds every type that can be a part of a serialized layer.</summary>
internal sealed class JsonAnalyzer(
    Compilation compilation,
    LayeredTypes types,
    DiagnosticBag diagnostics,
    CancellationToken cancellationToken)
{
    private const string ConverterAttribute = LayeredDataNames.JsonNamespace + ".JsonConverterAttribute";
    private const string ConstructorAttribute = LayeredDataNames.JsonNamespace + ".JsonConstructorAttribute";
    private const string IgnoreAttribute = LayeredDataNames.JsonNamespace + ".JsonIgnoreAttribute";
    private const string IncludeAttribute = LayeredDataNames.JsonNamespace + ".JsonIncludeAttribute";
    private const string NameAttribute = LayeredDataNames.JsonNamespace + ".JsonPropertyNameAttribute";
    private const string OrderAttribute = LayeredDataNames.JsonNamespace + ".JsonPropertyOrderAttribute";
    private const string RequiredAttribute = LayeredDataNames.JsonNamespace + ".JsonRequiredAttribute";

    private static readonly ImmutableArray<string> SupportedAttributes =
    [
        ConverterAttribute,
        ConstructorAttribute,
        IgnoreAttribute,
        IncludeAttribute,
        NameAttribute,
        OrderAttribute,
        RequiredAttribute,
        LayeredDataNames.JsonNamespace + ".JsonStringEnumMemberNameAttribute",
    ];

    private readonly HashSet<ITypeSymbol> _seen = new(SymbolEqualityComparer.Default);
    private readonly Queue<ITypeSymbol> _pending = new();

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
            and not TypeKind.Error
            and not TypeKind.Pointer
            and not TypeKind.FunctionPointer
            and not TypeKind.Dynamic;
        bool isUsable = hasName && !type.IsRefLikeType;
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
        if (type.TryGetNullableValue(out var value))
        {
            Use(value);
            return new JsonNullableForm(Type: type, Value: value);
        }

        if (FindConverter(type) is { } converter)
        {
            return new JsonConverterForm(Type: type, Converter: converter);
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
            Use(wrapper.Value);
            return new JsonWrapperForm(Type: type, Wrapper: wrapper);
        }

        if (Collections.Find(type) is { } collection)
        {
            return CollectionForm(type: type, collection: collection);
        }

        bool isObject = type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface }
            && !IsFromSystem(type);
        if (isObject)
        {
            return ObjectForm((INamedTypeSymbol) type);
        }
        return new JsonOptionsForm(type);
    }

    private static bool IsFromSystem(ITypeSymbol type)
    {
        string name = type.ContainingNamespace.ToDisplayString();
        return name == "System" || name.StartsWith("System.", StringComparison.Ordinal);
    }

    private JsonForm CollectionForm(ITypeSymbol type, CollectionModel collection)
    {
        if (collection.Kind == CollectionKind.Unsupported)
        {
            return new JsonOptionsForm(type);
        }

        Use(collection.Item);
        if (collection.DictionaryKey is { } key)
        {
            Use(key);
        }
        return new JsonCollectionForm(Type: type, Collection: collection);
    }

    private JsonForm ObjectForm(INamedTypeSymbol type)
    {
        bool isLayered = types.IsLayered(type) && types.IsOwn(type);
        var constructor = ConstructorOf(type: type, isLayered: isLayered);
        var properties = ImmutableArray.CreateBuilder<JsonPropertyModel>();
        bool isSupported = HasOnlySupportedAttributes(symbol: type, type: type);
        foreach (var symbol in PropertiesOf(type))
        {
            // Every attribute counts, also when the property is left out.
            bool isPropertySupported = HasOnlySupportedAttributes(symbol: symbol, type: type);
            isSupported = isSupported && isPropertySupported;
            if (TryCreateProperty(
                    symbol: symbol,
                    constructor: constructor,
                    isLayered: isLayered,
                    ret: out var property))
            {
                isSupported = isSupported && (!property.IsSet || CanBeSet(symbol));
                properties.Add(property);
            }
        }

        // Leaving something out silently would lose data.
        if (!isSupported)
        {
            return new JsonOptionsForm(type);
        }

        foreach (var property in properties.Where(x => x.Converter is null))
        {
            Use(property.Symbol.Type);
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

    private static List<IPropertySymbol> PropertiesOf(INamedTypeSymbol type)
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
                GetMethod.DeclaredAccessibility: Accessibility.Public,
            };
            if (isPublic)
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
        bool isLayered,
        out JsonPropertyModel ret)
    {
        ret = null!;
        string? ignoreCondition = IgnoreConditionOf(symbol);
        bool isInConstructor = constructor is not null && constructor.Parameters.Any(x => Matches(parameter: x, property: symbol));
        bool includesPrivate = isLayered || symbol.HasAttribute(IncludeAttribute);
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
        ret = new(
            Symbol: symbol,
            IsSet: isSet && !isInConstructor,
            IsRequired: isRequired,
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
            .First(x => x.HasConstantValue && Equals(objA: x.ConstantValue, objB: condition.Value))
            .Name;
    }

    private static INamedTypeSymbol? FindConverter(ISymbol symbol)
    {
        return symbol.FindAttribute(ConverterAttribute)
            ?.ConstructorValue() as INamedTypeSymbol;
    }

    private bool HasOnlySupportedAttributes(ISymbol symbol, INamedTypeSymbol type)
    {
        bool ret = true;
        foreach (var attribute in symbol.GetAttributes())
        {
            var attributeType = attribute.AttributeClass;
            bool isJson = attributeType?.ContainingNamespace?.ToDisplayString() == LayeredDataNames.JsonNamespace;
            if (!isJson || SupportedAttributes.Any(attributeType.HasMetadataName))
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

    private IMethodSymbol? ConstructorOf(INamedTypeSymbol type, bool isLayered)
    {
        if (type.IsAbstract)
        {
            return null;
        }

        var marked = type.InstanceConstructors.FirstOrDefault(x => x.HasAttribute(ConstructorAttribute));
        if (marked is not null)
        {
            var result1 = UsableOrNull(constructor: marked, usesPrivate: true);
            if (result1 is not null)
            {
                return result1;
            }

            return null;
        }

        var withoutParameters = type.InstanceConstructors.FirstOrDefault(x => x.Parameters.IsEmpty);
        var withProperties = ConstructorWithProperties(type);
        bool needsParameters = withoutParameters is null || HasPropertiesOnlyForConstructor(type, withProperties);
        if (needsParameters)
        {
            return withProperties;
        }

        var result = UsableOrNull(constructor: withoutParameters!, usesPrivate: isLayered);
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
    private static bool HasPropertiesOnlyForConstructor(INamedTypeSymbol type, IMethodSymbol? constructor)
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
