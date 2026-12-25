using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Anton.Utilities.Generators;

internal static class Symbols
{
    private static readonly SymbolDisplayFormat FullNameFormat =
        SymbolDisplayFormat.FullyQualifiedFormat
            .WithMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
                | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly SymbolDisplayFormat FullNameWithNullabilityFormat =
        FullNameFormat.AddMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>The name for generated code, without the nullability of the type itself.</summary>
    public static string FullName(this ITypeSymbol type)
    {
        return type
            .WithNullableAnnotation(NullableAnnotation.NotAnnotated)
            .ToDisplayString(FullNameWithNullabilityFormat);
    }

    /// <summary>The name with the nullability it was declared with.</summary>
    public static string DeclaredName(this ITypeSymbol type) => type.ToDisplayString(FullNameWithNullabilityFormat);

    /// <summary>The name without any nullable reference annotation, as <c>typeof</c> needs it.</summary>
    public static string RuntimeName(this ITypeSymbol type) => type.ToDisplayString(FullNameFormat);

    public static string EscapedName(this ISymbol symbol)
    {
        bool isKeyword = SyntaxFacts.GetKeywordKind(symbol.Name) != SyntaxKind.None;
        if (isKeyword)
        {
            return $"@{symbol.Name}";
        }
        return symbol.Name;
    }

    public static bool Is(this ISymbol? left, ISymbol? right)
    {
        return SymbolEqualityComparer.Default.Equals(x: left, y: right);
    }

    /// <summary>Compares metadata names like <c>Namespace.Outer+Type`1</c>.</summary>
    public static bool HasMetadataName(this ITypeSymbol? type, string name)
    {
        if (type is null || !name.EndsWith(type.MetadataName, StringComparison.Ordinal))
        {
            return false;
        }

        var parent = type.ContainingNamespace;
        bool isTopLevel = type.ContainingType is null;
        if (isTopLevel && $"{parent.ToDisplayString()}.{type.MetadataName}" == name)
        {
            return true;
        }

        return false;
    }

    public static AttributeData? FindAttribute(this ISymbol symbol, string name)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass.HasMetadataName(name))
            {
                return attribute;
            }
        }
        return null;
    }

    public static bool HasAttribute(this ISymbol symbol, string name) => symbol.FindAttribute(name) is not null;

    public static object? ConstructorValue(this AttributeData attribute)
    {
        if (attribute.ConstructorArguments.Length == 0)
        {
            return null;
        }

        var argument = attribute.ConstructorArguments[0];
        if (argument.Kind == TypedConstantKind.Array)
        {
            return null;
        }
        return argument.Value;
    }

    public static object? NamedValue(this AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
        {
            if (pair.Key == name)
            {
                return pair.Value.Value;
            }
        }
        return null;
    }

    public static bool TryGetNullableValue(this ITypeSymbol type, out ITypeSymbol underlying)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            underlying = nullable.TypeArguments[0];
            return true;
        }

        underlying = type;
        return false;
    }

    public static ITypeSymbol WithoutNullable(this ITypeSymbol type)
    {
        _ = type.TryGetNullableValue(out var underlying);
        return underlying;
    }

    /// <summary>The type and its base classes, the type first.</summary>
    public static IEnumerable<INamedTypeSymbol> SelfAndBases(this INamedTypeSymbol type)
    {
        for (var current = type;
             current is not null && current.SpecialType != SpecialType.System_Object;
             current = current.BaseType)
        {
            yield return current;
        }
    }

    /// <summary>The type and the types it is nested in, the type first.</summary>
    public static IEnumerable<INamedTypeSymbol> SelfAndOuterTypes(this INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            yield return current;
        }
    }

    /// <summary>Whether the type or one around it has type parameters.</summary>
    public static bool IsInGeneric(this INamedTypeSymbol type)
    {
        return type
            .SelfAndOuterTypes()
            .Any(x => x.IsGenericType);
    }

    public static IEnumerable<INamedTypeSymbol> BasesAndInterfaces(this INamedTypeSymbol type)
    {
        return type
            .SelfAndBases()
            .Skip(1)
            .Concat(type.AllInterfaces);
    }

    /// <summary>Whether something in the type doesn't exist, like while it is being typed.</summary>
    public static bool IsIncomplete(this ITypeSymbol type)
    {
        return type switch
        {
            IErrorTypeSymbol => true,
            IArrayTypeSymbol array => array.ElementType.IsIncomplete(),
            INamedTypeSymbol named => named.TypeArguments.Any(IsIncomplete),
            _ => false,
        };
    }

    public static bool IsFromSystem(this ITypeSymbol type)
    {
        string name = type.ContainingNamespace?.ToDisplayString() ?? "";
        if (name == "System")
        {
            return true;
        }

        if (name.StartsWith("System.", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    public static IEnumerable<INamedTypeSymbol> AllTypes(this INamespaceSymbol root)
    {
        var pending = new Stack<INamespaceOrTypeSymbol>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is INamedTypeSymbol type)
            {
                yield return type;
                foreach (var nested in type.GetTypeMembers())
                {
                    pending.Push(nested);
                }
                continue;
            }

            foreach (var member in ((INamespaceSymbol) current).GetMembers())
            {
                pending.Push(member);
            }
        }
    }

    public static bool IsAccessible(this Compilation compilation, ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol { IsFileLocal: true })
        {
            return false;
        }

        if (symbol is IArrayTypeSymbol array)
        {
            if (compilation.IsAccessible(array.ElementType))
            {
                return true;
            }

            return false;
        }

        if (symbol is INamedTypeSymbol { TypeArguments: var arguments }
            && arguments.Any(x => !compilation.IsAccessible(x)))
        {
            return false;
        }

        if (compilation.IsSymbolAccessibleWithin(symbol: symbol, within: compilation.Assembly))
        {
            return true;
        }

        return false;
    }

    /// <summary>What a member of a generated class has to be to show a value of the property.</summary>
    public static string MemberAccessibility(this IPropertySymbol property)
    {
        bool isPublic = property.DeclaredAccessibility == Accessibility.Public
            && property.Type.IsVisibleOutside();
        if (isPublic)
        {
            return "public";
        }
        return "internal";
    }

    /// <summary>Whether other projects can use the type.</summary>
    public static bool IsVisibleOutside(this ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            bool isElementVisible = array.ElementType.IsVisibleOutside();
            return isElementVisible;
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        bool isPublic = named
            .SelfAndOuterTypes()
            .All(x => x.DeclaredAccessibility == Accessibility.Public);
        if (!isPublic)
        {
            return false;
        }

        bool areArgumentsVisible = named.TypeArguments.All(IsVisibleOutside);
        return areArgumentsVisible;
    }

    /// <summary>
    /// Whether the property only shows other values. In another project this can't be told apart
    /// from a private setter, and the answer is no.
    /// </summary>
    public static bool IsComputed(this IPropertySymbol property)
    {
        bool isDeclaredHere = !property.DeclaringSyntaxReferences.IsEmpty;
        if (property.SetMethod is not null || !isDeclaredHere)
        {
            return false;
        }

        if (property.OverridesOneAccessor())
        {
            return false;
        }

        bool hasField = property.ContainingType
            .GetMembers()
            .OfType<IFieldSymbol>()
            .Any(x => x.AssociatedSymbol.Is(property));
        if (hasField)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Whether the property overrides one accessor, and the other is still the one of a base class.
    /// </summary>
    public static bool OverridesOneAccessor(this IPropertySymbol property)
    {
        bool isWhole = property is { GetMethod: not null, SetMethod: not null };
        if (isWhole)
        {
            return false;
        }

        for (var current = property.OverriddenProperty; current is not null; current = current.OverriddenProperty)
        {
            if (current is { GetMethod: not null, SetMethod: not null })
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether a generic type is inside its own type arguments so often that it has to be one that
    /// contains ever deeper types of itself, and following its properties would never end.
    /// </summary>
    public static bool IsExpanding(this ITypeSymbol type)
    {
        const int maxDepth = 6;
        return SelfNesting(type: type, outer: []) > maxDepth;
    }

    private static int SelfNesting(ITypeSymbol type, ImmutableList<ITypeSymbol> outer)
    {
        if (type is IArrayTypeSymbol array)
        {
            int inItem = SelfNesting(type: array.ElementType, outer: outer);
            return inItem;
        }

        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return 0;
        }

        var definition = named.OriginalDefinition;
        int own = outer.Count(x => x.Is(definition));
        var inside = outer.Add(definition);
        int inArguments = named.TypeArguments.Max(x => SelfNesting(type: x, outer: inside));
        return Math.Max(val1: own, val2: inArguments);
    }

    /// <summary>Whether using the symbol is a compile error.</summary>
    public static bool IsObsoleteError(this ISymbol symbol)
    {
        var arguments = symbol.FindAttribute("System.ObsoleteAttribute")?.ConstructorArguments;
        bool isError = arguments is [_, { Value: true }];
        return isError;
    }

    /// <summary>Whether generated code can assign the property of an existing object.</summary>
    public static bool IsSettable(this Compilation compilation, IPropertySymbol property)
    {
        return property.SetMethod is { IsInitOnly: false } setter && compilation.IsAccessible(setter);
    }

    public static bool IsPartial(this INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        return type.DeclaringSyntaxReferences.Any(x =>
        {
            return x.GetSyntax(cancellationToken)
                is TypeDeclarationSyntax declaration
                && declaration.Modifiers.Any(SyntaxKind.PartialKeyword);
        });
    }

    /// <summary>
    /// Whether another generator can replace the constructor that the class only has until it
    /// declares one: something has to give the read-only fields their values.
    /// </summary>
    public static bool CanLoseConstructor(this INamedTypeSymbol type)
    {
        bool hasDeclaredConstructor = type.InstanceConstructors.Any(x => !x.IsImplicitlyDeclared);
        if (hasDeclaredConstructor || !type.IsPartial(CancellationToken.None))
        {
            return false;
        }

        if (type
           .GetMembers()
           .OfType<IFieldSymbol>()
           .Where(x => x is { IsStatic: false, IsReadOnly: true, IsImplicitlyDeclared: false })
           .SelectMany(x => x.DeclaringSyntaxReferences)
           .Any(x => x.GetSyntax() is VariableDeclaratorSyntax { Initializer: null }))
        {
            return true;
        }

        return false;
    }

    /// <summary>Turns a type or assembly name into an identifier.</summary>
    public static string ToIdentifier(string name)
    {
        var characters = name.Select(x => SyntaxFacts.IsIdentifierPartCharacter(x) ? x : '_');
        string ret = string.Concat(characters);
        bool startsWell = ret.Length > 0 && SyntaxFacts.IsIdentifierStartCharacter(ret[0]);
        if (startsWell)
        {
            return ret;
        }
        return $"_{ret}";
    }

    /// <summary>The static member with the one object of the class, when it has such a member.</summary>
    public static ISymbol? InstanceMember(this INamedTypeSymbol type, Compilation compilation)
    {
        return type
            .InstanceMembers()
            .FirstOrDefault(compilation.IsAccessible);
    }

    private static IEnumerable<ISymbol> InstanceMembers(this INamedTypeSymbol type)
    {
        return type
            .GetMembers("Instance")
            .Where(x => x.IsStatic)
            .Where(x => x switch
            {
                IPropertySymbol property => property.Type.Is(type),
                IFieldSymbol field => field.Type.Is(type),
                _ => false,
            });
    }

    /// <summary>Whether generated code can get an object of the class without knowing more about it.</summary>
    public static bool HasInstance(this INamedTypeSymbol type, Compilation compilation)
    {
        if (type.InstanceMember(compilation) is not null)
        {
            return true;
        }

        bool canCreate = type.InstanceConstructors.Any(x => x.Parameters.IsEmpty && compilation.IsAccessible(x));
        return canCreate;
    }

    /// <summary>The same for the generated code of any project.</summary>
    public static bool HasPublicInstance(this INamedTypeSymbol type)
    {
        bool isPublic = type
            .InstanceConstructors
            .Where(x => x.Parameters.IsEmpty)
            .Concat(type.InstanceMembers())
            .Any(x => x.DeclaredAccessibility == Accessibility.Public);
        return isPublic;
    }

    /// <summary>Whether the last parameter takes the context that notes changes.</summary>
    public static bool TakesContext(this IMethodSymbol method)
    {
        if (method.Parameters.IsEmpty)
        {
            return false;
        }

        var last = method.Parameters[method.Parameters.Length - 1];
        bool isContext = last.RefKind == RefKind.None && last.Type.HasMetadataName(RuntimeNames.OperationContext);
        return isContext;
    }

    public static ImmutableArray<IParameterSymbol> ParametersWithoutContext(this IMethodSymbol method)
    {
        if (!method.TakesContext())
        {
            return method.Parameters;
        }
        return method.Parameters.RemoveAt(method.Parameters.Length - 1);
    }

    public static ImmutableArray<IMethodSymbol> Methods(this ITypeSymbol type)
    {
        return type
            .GetMembers()
            .OfType<IMethodSymbol>()
            .Where(x => x.MethodKind == MethodKind.Ordinary)
            .ToImmutableArray();
    }
}
