using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Types that the operations of a type need, found while looking at its properties.</summary>
internal interface ITypeUses
{
    void UseLayered(INamedTypeSymbol type);
    void UseKeyedList(ITypeSymbol item);
}

/// <summary>What the properties of a class are needed for.</summary>
internal enum PropertyUse
{
    /// <summary>Generated code merges them one by one.</summary>
    Merge,

    /// <summary>Handwritten code merges and copies the class, and can work with any property.</summary>
    Handwritten,

    /// <summary>The class is never merged, only read to build another one.</summary>
    Read,
}

/// <summary>Decides how each property of a layered type merges.</summary>
internal sealed class PropertyAnalyzer(
    Compilation compilation,
    LayeredTypes types,
    KeyAnalyzer keys,
    DiagnosticBag diagnostics,
    ITypeUses uses,
    CancellationToken cancellationToken)
{
    public ImmutableArray<PropertyModel> Analyze(
        INamedTypeSymbol type,
        IMethodSymbol? constructor,
        PropertyUse use)
    {
        bool isConfig = type.HasAttribute(RuntimeNames.LayeredData);
        var symbols = new List<IPropertySymbol>();
        foreach (var current in type.SelfAndBases().Reverse())
        {
            ReportFields(current);
            foreach (var member in current.GetMembers())
            {
                RemoveReplaced(properties: symbols, member: member);
                if (member is IPropertySymbol property && TakesPart(property: property, use: use))
                {
                    symbols.Add(property);
                }
            }
        }

        return symbols
            .Select(x => Model(
                property: x,
                constructor: constructor,
                isConfig: isConfig,
                use: use))
            .ToImmutableArray();
    }

    private void RemoveReplaced(List<IPropertySymbol> properties, ISymbol member)
    {
        int index = properties.FindIndex(x => x.Name == member.Name);
        if (index < 0)
        {
            return;
        }

        if (!member.IsOverride)
        {
            diagnostics.Report(
                descriptor: Diagnostics.NotSettable,
                symbol: properties[index],
                arguments: $"'{member.ContainingType.Name}' hides it; rename one of them");
        }
        properties.RemoveAt(index);
    }

    private void ReportFields(INamedTypeSymbol type)
    {
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            bool isVisibleState = field is { IsStatic: false, IsImplicitlyDeclared: false }
                && field.DeclaredAccessibility != Accessibility.Private;
            if (isVisibleState)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.NotSettable,
                    symbol: field,
                    arguments: "it is a field; make it a property, or private");
            }
        }
    }

    private bool TakesPart(IPropertySymbol property, PropertyUse use)
    {
        bool isOrdinary = property is
        {
            IsStatic: false,
            IsIndexer: false,
            IsImplicitlyDeclared: false,
            ExplicitInterfaceImplementations.IsEmpty: true,
            DeclaredAccessibility: not Accessibility.Private,
        };
        if (!isOrdinary)
        {
            return false;
        }

        if (property.IsComputed())
        {
            return false;
        }

        bool isCompiledWithoutSetter = property is { SetMethod: null, DeclaringSyntaxReferences.IsEmpty: true };
        bool hidesSetter = isCompiledWithoutSetter && !property.OverridesOneAccessor();
        if (hidesSetter)
        {
            ReportHiddenSetter(property);
            return false;
        }

        string? problem = null;
        if (HasObsoleteError(property: property, use: use))
        {
            problem = "using it is an error, because it is obsolete; make that a warning";
        }
        else if (property.DeclaredAccessibility != Accessibility.Public)
        {
            problem = "it isn't public; make it public, or private";
        }
        else if (IsHalfOverridden(property: property, use: use))
        {
            problem = "it overrides only one accessor; override both";
        }
        else if (use != PropertyUse.Read && property.SetMethod is null)
        {
            problem = "it has no setter; add 'init' or a private setter";
        }
        else if (use != PropertyUse.Read && IsUnreachableInGeneric(property))
        {
            problem = "its setter isn't accessible, and it is declared by a generic class; add 'set'";
        }
        else if (property.GetMethod is not { } getter || !compilation.IsAccessible(getter))
        {
            problem = "its getter isn't accessible";
        }
        else if (property.Type.IsIncomplete())
        {
            problem = "its type isn't declared where the generator can see it";
        }

        if (problem is null)
        {
            return true;
        }

        diagnostics.Report(
            descriptor: Diagnostics.NotSettable,
            symbol: property,
            arguments: problem);
        return false;
    }

    private static bool HasObsoleteError(IPropertySymbol property, PropertyUse use)
    {
        if (property.IsObsoleteError() || property.GetMethod?.IsObsoleteError() == true)
        {
            return true;
        }

        if (use != PropertyUse.Read && property.SetMethod?.IsObsoleteError() == true)
        {
            return true;
        }
        return false;
    }

    private static bool IsHalfOverridden(IPropertySymbol property, PropertyUse use)
    {
        bool isRead = use == PropertyUse.Read && property.GetMethod is not null;
        if (isRead || !property.OverridesOneAccessor())
        {
            return false;
        }
        return true;
    }

    private bool IsUnreachableInGeneric(IPropertySymbol property)
    {
        return property.ContainingType.IsGenericType && !compilation.IsSettable(property);
    }

    /// <summary>What isn't public doesn't have to be visible in the compiled project at all.</summary>
    private void ReportHiddenSetter(IPropertySymbol property)
    {
        if (property.DeclaredAccessibility == Accessibility.Public && !property.ContainingType.IsFromSystem())
        {
            diagnostics.Report(descriptor: Diagnostics.HiddenSetter, symbol: property);
        }
    }

    private PropertyModel Model(
        IPropertySymbol property,
        IMethodSymbol? constructor,
        bool isConfig,
        PropertyUse use)
    {
        bool isMerged = use == PropertyUse.Merge;
        var value = property.Type.WithoutNullable();
        var collection = Collections.Find(value);
        var wrapper = types.Wrappers.Find(value);
        var mergeMethod = MergeMethodOf(property);
        var shape = MergeShape.Replace;
        if (use != PropertyUse.Read)
        {
            shape = ShapeOf(
                property: property,
                value: value,
                collection: collection,
                isMerged: isMerged && mergeMethod is null);
        }
        var unset = UnsetFormOf(
            property: property,
            constructor: constructor,
            collection: collection,
            wrapper: wrapper,
            shape: shape);
        if (isMerged)
        {
            ReportUnset(
                property: property,
                unset: unset,
                wrapper: wrapper,
                isConfig: isConfig);
        }

        bool isGeneratedMerge = shape == MergeShape.Operations && types.MergerOf(value) is null;
        bool isKeyedList = isGeneratedMerge && collection is not null;
        return new(
            Symbol: property,
            Value: value,
            Unset: unset,
            Shape: shape,
            IsKeyedList: isKeyedList,
            Collection: collection,
            Wrapper: wrapper,
            MergeMethod: mergeMethod);
    }

    private MergeShape ShapeOf(
        IPropertySymbol property,
        ITypeSymbol value,
        CollectionModel? collection,
        bool isMerged)
    {
        if (property.HasAttribute(RuntimeNames.Immutable))
        {
            return MergeShape.Replace;
        }

        // How items merge by their keys doesn't change when only copying a list is handwritten.
        bool isHandwritten = collection is null
            ? types.HasHandwrittenOperations(value)
            : types.MergerOf(value) is not null;
        if (isHandwritten)
        {
            if (value is INamedTypeSymbol handled && types.IsLayered(handled))
            {
                uses.UseLayered(handled);
            }
            return MergeShape.Operations;
        }

        if (collection is not null)
        {
            return CollectionShapeOf(
                property: property,
                collection: collection,
                isMerged: isMerged);
        }

        ReportOpenValue(property: property, value: value);
        if (value is INamedTypeSymbol named && types.IsLayered(named))
        {
            uses.UseLayered(named);
            return MergeShape.Operations;
        }
        ReportMissingOperations(property: property, value: value);
        return MergeShape.Replace;
    }

    /// <summary>Layers would share such a value, and updates of the config would change them all.</summary>
    private void ReportMissingOperations(IPropertySymbol property, ITypeSymbol value)
    {
        if (LayeredTypes.IsImmutable(value))
        {
            return;
        }

        bool isOwnClass = types.IsOwn(value) && value.TypeKind == TypeKind.Class;
        if (isOwnClass)
        {
            // Looking at it reports why it can't merge.
            if (value is INamedTypeSymbol { IsAbstract: false } named)
            {
                uses.UseLayered(named);
            }
            return;
        }

        var mutable = SharedParts.FindMutable(value);
        if (mutable.Is(value) || value.HasAttribute(RuntimeNames.Built))
        {
            diagnostics.Report(
                descriptor: Diagnostics.OperationsMissing,
                symbol: property,
                arguments: value.Name);
        }
        else if (mutable is not null)
        {
            string name = mutable.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: $"nothing copies the '{name}' inside it");
        }
    }

    /// <summary>What a derived type adds would be lost, because nothing says how to find it.</summary>
    private void ReportOpenValue(IPropertySymbol property, ITypeSymbol value)
    {
        bool isAbstract = value.TypeKind == TypeKind.Interface
            || value is { TypeKind: TypeKind.Class, IsAbstract: true };
        bool isOpen = isAbstract || types.HasDerivedTypes(value);
        bool isHandled = LayeredTypes.IsHierarchyRoot(value) || !MustSayHowItMerges(value);
        if (!isOpen || isHandled)
        {
            return;
        }

        diagnostics.Report(
            descriptor: Diagnostics.AbstractValue,
            symbol: property,
            arguments: value.Name);
    }

    // Other projects and the base library decide for themselves what is immutable.
    private bool MustSayHowItMerges(ITypeSymbol type)
    {
        return types.IsOwn(type) && !LayeredTypes.IsImmutable(type);
    }

    private MergeShape CollectionShapeOf(
        IPropertySymbol property,
        CollectionModel collection,
        bool isMerged)
    {
        var item = collection.Item;
        if (collection.Kind == CollectionKind.Unsupported)
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: "use List, Dictionary, HashSet, an array or a read-only collection");
            return MergeShape.Replace;
        }

        if (!collection.IsCopied && Collections.Find(item.WithoutNullable()) is { IsCopied: true })
        {
            string name = item.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: $"nothing copies the '{name}' inside a read-only collection");
            return MergeShape.Replace;
        }

        var innermost = Innermost(item);
        if (Collections.Find(innermost) is not null)
        {
            string name = innermost.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: $"nothing copies the '{name}' inside it");
            return MergeShape.Replace;
        }

        bool isLayered = types.IsLayered(innermost);
        bool hasKey = HasKey(item);
        var copied = collection.IsCopied ? MergeShape.ReplaceCopy : MergeShape.Replace;
        if (!isLayered && !hasKey)
        {
            ReportMissingOperations(property: property, value: innermost);
            return copied;
        }

        ReportOpenValue(property: property, value: innermost);
        if (!isMerged && collection.IsCopied)
        {
            // Handwritten code merges it, so its items only have to be copied.
            if (innermost is INamedTypeSymbol used && isLayered)
            {
                uses.UseLayered(used);
            }
            return copied;
        }

        bool isClass = item.IsReferenceType && Collections.Find(item) is null;
        bool isListOfClasses = isClass && collection.Kind == CollectionKind.List;
        if (!isListOfClasses)
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: $"only a List of classes can merge '{innermost.Name}' items by their key");
            return MergeShape.Replace;
        }

        if (!hasKey)
        {
            ReportItemsWithoutKey(property: property, item: item);
            if (!LayeredTypes.IsHierarchyRoot(item))
            {
                uses.UseLayered((INamedTypeSymbol) item);
                return copied;
            }
        }
        uses.UseKeyedList(item);
        return MergeShape.Operations;
    }

    /// <summary>What the innermost collections of a type hold, or an unsupported collection.</summary>
    private static ITypeSymbol Innermost(ITypeSymbol type)
    {
        var ret = type.WithoutNullable();
        while (Collections.Find(ret) is { Kind: not CollectionKind.Unsupported } collection)
        {
            ret = collection.Item.WithoutNullable();
        }
        return ret;
    }

    private void ReportItemsWithoutKey(IPropertySymbol property, ITypeSymbol item)
    {
        if (!LayeredTypes.IsHierarchyRoot(item))
        {
            diagnostics.Report(
                descriptor: Diagnostics.ItemsWithoutKey,
                symbol: property,
                arguments: item.Name);
            return;
        }

        // Merging a member of another project without a key throws.
        foreach (var member in OwnMembersOf(item))
        {
            bool hasKey = types.HasRegisteredKey(member) || keys.Find(member) is not null;
            if (!hasKey)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.ItemsWithoutKey,
                    symbol: property,
                    arguments: member.Name);
            }
        }
    }

    private IEnumerable<INamedTypeSymbol> OwnMembersOf(ITypeSymbol root)
    {
        return compilation.Assembly.GlobalNamespace
            .AllTypes()
            .Where(x => x is { IsAbstract: false, TypeKind: TypeKind.Class })
            .Where(x => x.BasesAndInterfaces().Any(y => y.Is(root)));
    }

    private bool HasKey(ITypeSymbol item)
    {
        if (types.HasRegisteredKey(item))
        {
            return true;
        }

        if (item is INamedTypeSymbol named && keys.Find(named) is not null)
        {
            return true;
        }

        return false;
    }

    public static bool IsNullable(IPropertySymbol property)
    {
        if (property.Type.TryGetNullableValue(out _))
        {
            return true;
        }

        // Without nullable annotations nothing says that a reference is always set.
        bool isAnnotated = property.NullableAnnotation != NullableAnnotation.NotAnnotated;
        if (property.Type.IsReferenceType && isAnnotated)
        {
            return true;
        }

        return false;
    }

    private UnsetForm UnsetFormOf(
        IPropertySymbol property,
        IMethodSymbol? constructor,
        CollectionModel? collection,
        WrapperModel? wrapper,
        MergeShape shape)
    {
        if (IsNullable(property))
        {
            return UnsetForm.Null;
        }

        if (wrapper?.Optional is not null)
        {
            return UnsetForm.OptionalWrapper;
        }

        if (collection is { Kind: not CollectionKind.Unsupported })
        {
            return UnsetForm.EmptyCollection;
        }

        bool isAlwaysSet = property.IsRequired || property.HasAttribute(RuntimeNames.Key);
        if (isAlwaysSet || IsSetByConstructor(property: property, constructor: constructor))
        {
            // Generated code creates objects without their values, so references can still be null.
            if (property.Type.IsReferenceType)
            {
                return UnsetForm.Null;
            }
            return UnsetForm.Never;
        }

        bool isMerged = shape == MergeShape.Operations && types.IsLayered(property.Type);
        if (isMerged && !LayeredTypes.IsHierarchyRoot(property.Type))
        {
            return UnsetForm.EmptyObject;
        }

        return UnsetForm.Undefined;
    }

    private static bool IsSetByConstructor(IPropertySymbol property, IMethodSymbol? constructor)
    {
        if (constructor is null)
        {
            return false;
        }

        if (constructor.Parameters.Any(x => !x.HasExplicitDefaultValue && x.Name == property.Name))
        {
            return true;
        }

        return false;
    }

    private void ReportUnset(
        IPropertySymbol property,
        UnsetForm unset,
        WrapperModel? wrapper,
        bool isConfig)
    {
        var initializer = InitializerOf(property);
        bool startsNull = initializer is not null && StartingValues.IsNull(initializer);
        bool canStartNull = unset is UnsetForm.Null or UnsetForm.Never || !property.Type.IsReferenceType;
        if (startsNull && !canStartNull)
        {
            diagnostics.Report(descriptor: Diagnostics.StartsNull, symbol: property);
            return;
        }

        if (unset == UnsetForm.Undefined)
        {
            diagnostics.Report(
                descriptor: Diagnostics.NoUnsetValue,
                symbol: property,
                arguments: "nullable, required, or an optional wrapper");
            return;
        }

        bool isAlwaysDefault = isConfig && unset == UnsetForm.Never;
        if (isAlwaysDefault)
        {
            // Every layer starts with an object that nobody gave values to.
            diagnostics.Report(
                descriptor: Diagnostics.NoUnsetValue,
                symbol: property,
                arguments: "nullable, or an optional wrapper");
            return;
        }

        bool hasNoValue = initializer is null || startsNull;
        bool startsDefault = hasNoValue || StartingValues.IsPlainNew(initializer!);
        if (startsDefault && wrapper is { HasCustomSentinel: true, Optional: { } optional } && unset == UnsetForm.OptionalWrapper)
        {
            diagnostics.Report(
                descriptor: Diagnostics.OptionalNeedsStartingValue,
                symbol: property,
                arguments: optional.Name);
            return;
        }

        if (initializer is null)
        {
            return;
        }

        bool hidesUpperLayers = unset switch
        {
            UnsetForm.Null => !startsNull,
            UnsetForm.OptionalWrapper => !startsDefault && !StartingValues.IsNamed(initializer, name: "Null"),
            UnsetForm.EmptyCollection => StartingValues.HasItems(initializer, compilation: compilation, cancellationToken: cancellationToken),
            UnsetForm.EmptyObject => !StartingValues.IsPlainNew(initializer),
            _ => false,
        };
        if (hidesUpperLayers)
        {
            diagnostics.Report(descriptor: Diagnostics.StartsWithValue, symbol: property);
        }
    }

    private ExpressionSyntax? InitializerOf(IPropertySymbol property)
    {
        return property.DeclaringSyntaxReferences
            .Select(x => x.GetSyntax(cancellationToken))
            .OfType<PropertyDeclarationSyntax>()
            .Select(x => x.Initializer?.Value)
            .FirstOrDefault(x => x is not null);
    }

    private IMethodSymbol? MergeMethodOf(IPropertySymbol property)
    {
        if (property.FindAttribute(RuntimeNames.MergeMethod) is not { } attribute)
        {
            return null;
        }

        string type = property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var result = NamedMethod(
           property: property,
           attribute: attribute,
           fits: x => IsPropertyMerge(method: x, property: property),
           expected: $"'static {type} Method({type} from, {type} into)', which can also take an OperationContext");
        return result;
    }

    private static bool IsPropertyMerge(IMethodSymbol method, IPropertySymbol property)
    {
        if (method.ParametersWithoutContext().Length != 2)
        {
            return false;
        }

        if (!method.Parameters[1].Type.Is(property.Type))
        {
            return false;
        }

        // It runs only when the lower layer has a value, so it can take that value unwrapped.
        return IsPropertyOrValue(method.Parameters[0].Type) && IsPropertyOrValue(method.ReturnType);

        bool IsPropertyOrValue(ITypeSymbol type)
        {
            return type.Is(property.Type) || type.Is(property.Type.WithoutNullable());
        }
    }

    /// <summary>Finds a static method that an attribute of the property names.</summary>
    public IMethodSymbol? NamedMethod(
        IPropertySymbol property,
        AttributeData attribute,
        Func<IMethodSymbol, bool> fits,
        string expected)
    {
        string name = attribute.ConstructorValue() as string ?? "";
        var ret = property.ContainingType
            .SelfAndBases()
            .SelectMany(x => x.GetMembers(name))
            .OfType<IMethodSymbol>()
            .Where(x => x is { IsStatic: true, IsGenericMethod: false })
            .FirstOrDefault(fits);
        if (ret is null)
        {
            diagnostics.Report(
                descriptor: Diagnostics.NamedMethod,
                symbol: property,
                arguments: [name, expected]);
            return null;
        }

        if (!compilation.IsAccessible(ret))
        {
            diagnostics.Report(descriptor: Diagnostics.RoleNotAccessible, symbol: ret);
            return null;
        }
        return ret;
    }
}
