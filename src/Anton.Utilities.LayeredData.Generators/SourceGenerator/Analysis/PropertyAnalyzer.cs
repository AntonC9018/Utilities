using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Types that the operations of a type need, found while looking at its properties.</summary>
internal interface ITypeUses
{
    void UseLayered(INamedTypeSymbol type);
    void UseKeyedList(ITypeSymbol item);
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
    /// <param name="isMerged">Whether generated code merges the properties one by one.</param>
    public ImmutableArray<PropertyModel> Analyze(
        INamedTypeSymbol type,
        IMethodSymbol? constructor,
        bool isMerged)
    {
        var symbols = new List<IPropertySymbol>();
        foreach (var current in type.SelfAndBases().Reverse())
        {
            ReportFields(current);
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (!TakesPart(property))
                {
                    continue;
                }

                // A derived class can override or hide a property.
                symbols.RemoveAll(x => x.Name == property.Name);
                symbols.Add(property);
            }
        }

        return symbols
            .Select(x => Model(
                property: x,
                constructor: constructor,
                isMerged: isMerged))
            .ToImmutableArray();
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

    private bool TakesPart(IPropertySymbol property)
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

        bool isComputed = property.SetMethod is null && !IsAutomatic(property);
        if (isComputed)
        {
            return false;
        }

        string? problem = null;
        if (property.DeclaredAccessibility != Accessibility.Public)
        {
            problem = "it isn't public; make it public, or private";
        }
        else if (property.SetMethod is null)
        {
            problem = "it has no setter; add 'init' or a private setter";
        }
        else if (property.ContainingType.IsGenericType && !compilation.IsSettable(property))
        {
            problem = "its setter isn't accessible, and it is declared by a generic class; add 'set'";
        }
        else if (property.GetMethod is not { } getter || !compilation.IsAccessible(getter))
        {
            problem = "its getter isn't accessible";
        }
        else if (property.Type.TypeKind == TypeKind.Error)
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

    private static bool IsAutomatic(IPropertySymbol property)
    {
        return property.ContainingType
            .GetMembers()
            .OfType<IFieldSymbol>()
            .Any(x => x.AssociatedSymbol.Is(property));
    }

    private PropertyModel Model(
        IPropertySymbol property,
        IMethodSymbol? constructor,
        bool isMerged)
    {
        var value = property.Type.WithoutNullable();
        var collection = Collections.Find(value);
        var wrapper = types.Wrappers.Find(value);
        var shape = ShapeOf(
            property: property,
            value: value,
            collection: collection);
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
                wrapper: wrapper);
        }

        bool isOnlyCustomMerger = IsOnlyCustomMerger(value);
        return new(
            Symbol: property,
            Value: value,
            Unset: unset,
            Shape: shape,
            CopiesWithOperations: shape == MergeShape.Operations && !isOnlyCustomMerger,
            Collection: collection,
            Wrapper: wrapper,
            MergeMethod: MergeMethodOf(property));
    }

    private MergeShape ShapeOf(
        IPropertySymbol property,
        ITypeSymbol value,
        CollectionModel? collection)
    {
        if (property.HasAttribute(LayeredDataNames.Immutable))
        {
            return MergeShape.Replace;
        }

        if (types.HasHandwrittenMerger(value))
        {
            if (value is INamedTypeSymbol handled && types.IsLayered(handled))
            {
                uses.UseLayered(handled);
            }
            return MergeShape.Operations;
        }

        if (collection is not null)
        {
            return CollectionShapeOf(property: property, collection: collection);
        }

        if (value is INamedTypeSymbol named && types.IsLayered(named))
        {
            uses.UseLayered(named);
            return MergeShape.Operations;
        }

        bool isOpen = value.TypeKind == TypeKind.Interface
            || value is { TypeKind: TypeKind.Class, IsAbstract: true };
        if (isOpen && MustSayHowItMerges(value))
        {
            diagnostics.Report(
                descriptor: Diagnostics.AbstractValue,
                symbol: property,
                arguments: value.Name);
        }
        return MergeShape.Replace;
    }

    // Other projects and the base library decide for themselves what is immutable.
    private bool MustSayHowItMerges(ITypeSymbol type)
    {
        return types.IsOwn(type) && !LayeredTypes.IsImmutable(type);
    }

    /// <summary>Whether handwritten code merges a type that nothing else says how to copy.</summary>
    private bool IsOnlyCustomMerger(ITypeSymbol type)
    {
        if (!types.HasHandwrittenMerger(type))
        {
            return false;
        }

        if (types.IsLayered(type) || types.HasHandwrittenOperations(type))
        {
            return false;
        }

        return true;
    }

    private MergeShape CollectionShapeOf(IPropertySymbol property, CollectionModel collection)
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

        bool isLayered = types.IsLayered(item);
        bool hasKey = HasKey(item);
        if (!isLayered && !hasKey)
        {
            if (collection.IsCopied)
            {
                return MergeShape.ReplaceCopy;
            }
            return MergeShape.Replace;
        }

        if (collection.Kind != CollectionKind.List || !item.IsReferenceType)
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedCollection,
                symbol: property,
                arguments: $"only a List of classes can merge '{item.Name}' items by their key");
            return MergeShape.Replace;
        }

        if (!hasKey)
        {
            ReportItemsWithoutKey(property: property, item: item);
        }
        uses.UseKeyedList(item);
        return MergeShape.Operations;
    }

    private void ReportItemsWithoutKey(IPropertySymbol property, ITypeSymbol item)
    {
        // Another project can have a handwritten comparer that isn't visible here. If it has none,
        // merging the list throws.
        if (!types.IsOwn(item))
        {
            return;
        }

        if (!LayeredTypes.IsHierarchyRoot(item))
        {
            diagnostics.Report(
                descriptor: Diagnostics.ItemsWithoutKey,
                symbol: property,
                arguments: item.Name);
            return;
        }

        foreach (var member in OwnMembersOf(item))
        {
            bool hasKey = types.HasHandwrittenKey(member) || keys.Find(member) is not null;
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
        if (types.HasHandwrittenKey(item))
        {
            return true;
        }

        if (item is INamedTypeSymbol named && keys.Find(named) is not null)
        {
            return true;
        }

        return false;
    }

    private static bool IsNullable(IPropertySymbol property)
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

        bool isAlwaysSet = property.IsRequired || property.HasAttribute(LayeredDataNames.Key);
        if (isAlwaysSet || IsSetByConstructor(property: property, constructor: constructor))
        {
            return UnsetForm.Never;
        }

        if (collection is { Kind: not CollectionKind.Unsupported })
        {
            return UnsetForm.EmptyCollection;
        }

        if (shape == MergeShape.Operations && types.IsLayered(property.Type))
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
        WrapperModel? wrapper)
    {
        var initializer = property.DeclaringSyntaxReferences
            .Select(x => x.GetSyntax(cancellationToken))
            .OfType<PropertyDeclarationSyntax>()
            .Select(x => x.Initializer?.Value)
            .FirstOrDefault(x => x is not null);
        bool startsNull = initializer is not null && IsNull(initializer);
        bool canStartNull = unset is UnsetForm.Null or UnsetForm.Never || !property.Type.IsReferenceType;
        if (startsNull && !canStartNull)
        {
            diagnostics.Report(descriptor: Diagnostics.StartsNull, symbol: property);
            return;
        }

        if (unset == UnsetForm.Undefined)
        {
            diagnostics.Report(descriptor: Diagnostics.NoUnsetValue, symbol: property);
            return;
        }

        if (initializer is null)
        {
            if (unset == UnsetForm.OptionalWrapper && wrapper!.HasCustomSentinel)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.OptionalNeedsStartingValue,
                    symbol: property,
                    arguments: wrapper.Optional!.Name);
            }
            return;
        }

        bool hidesUpperLayers = unset switch
        {
            UnsetForm.Null => !startsNull,
            UnsetForm.EmptyCollection => HasItems(initializer),
            _ => false,
        };
        if (hidesUpperLayers)
        {
            diagnostics.Report(descriptor: Diagnostics.StartsWithValue, symbol: property);
        }
    }

    private static bool IsNull(ExpressionSyntax expression)
    {
        if (expression is PostfixUnaryExpressionSyntax { RawKind: (int) SyntaxKind.SuppressNullableWarningExpression } suppressed)
        {
            if (IsNull(suppressed.Operand))
            {
                return true;
            }

            return false;
        }

        if (expression.Kind()
           is SyntaxKind.NullLiteralExpression
           or SyntaxKind.DefaultLiteralExpression
           or SyntaxKind.DefaultExpression)
        {
            return true;
        }

        return false;
    }

    private static bool HasItems(ExpressionSyntax expression)
    {
        return expression switch
        {
            CollectionExpressionSyntax collection => collection.Elements.Count > 0,
            BaseObjectCreationExpressionSyntax creation => creation.Initializer?.Expressions.Count > 0,
            _ => false,
        };
    }

    private IMethodSymbol? MergeMethodOf(IPropertySymbol property)
    {
        if (property.FindAttribute(LayeredDataNames.MergeMethod) is not { } attribute)
        {
            return null;
        }

        string type = property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var result = NamedMethod(
           property: property,
           attribute: attribute,
           fits: x => IsPropertyMerge(method: x, property: property),
           expected: $"'static {type} Method({type} from, {type} into)'");
        if (result is not null)
        {
            return result;
        }

        return null;
    }

    private static bool IsPropertyMerge(IMethodSymbol method, IPropertySymbol property)
    {
        if (method.Parameters.Length != 2)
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
