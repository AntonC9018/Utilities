using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Anton.Utilities.Wrappers.SourceGenerator;

[Generator(LanguageNames.CSharp)]
public sealed class WrapperGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Anton.Utilities.Wrappers.WrapperAttribute";

    private static readonly DiagnosticDescriptor InvalidWrapper = new(
        id: "AUW0001",
        title: "Invalid wrapper declaration",
        messageFormat: "Wrapper '{0}' must be a partial readonly record struct with exactly one positional parameter",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidOptional = new(
        id: "AUW0002",
        title: "Invalid optional wrapper declaration",
        messageFormat: "Optional type '{0}' must be a partial readonly record struct without members that conflict with generated members",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidSentinel = new(
        id: "AUW0003",
        title: "Invalid null sentinel",
        messageFormat: "Null sentinel member '{0}' must be a static field or property of type '{1}' on the wrapper",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var wrappers = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, _) => GetWrapper(attributeContext));

        context.RegisterSourceOutput(wrappers, static (productionContext, info) =>
        {
            Generate(productionContext, info);
        });
    }

    private static WrapperInfo GetWrapper(GeneratorAttributeSyntaxContext context)
    {
        var symbol = (INamedTypeSymbol) context.TargetSymbol;
        var declaration = (TypeDeclarationSyntax) context.TargetNode;
        var constructor = symbol.InstanceConstructors.FirstOrDefault(IsValueConstructor);
        var declarations = symbol.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .ToArray();
        var valid = IsValidWrapper(symbol, declaration, declarations, constructor);
        var attribute = context.Attributes[0];
        var optionalType = GetNamedType(attribute, "OptionalType");
        var sentinelName = GetString(attribute, "NullSentinelMember");

        return new WrapperInfo(
            Symbol: symbol,
            Declaration: declaration,
            Constructor: constructor,
            Valid: valid,
            OptionalType: optionalType,
            SentinelName: sentinelName);
    }

    private static bool IsValueConstructor(IMethodSymbol candidate)
    {
        var hasOneParameter = candidate.Parameters.Length == 1;
        if (candidate.IsStatic || !hasOneParameter)
        {
            return false;
        }

        if (candidate.Parameters[0].Name != "Value")
        {
            return false;
        }

        return true;
    }

    private static bool IsValidWrapper(INamedTypeSymbol symbol, TypeDeclarationSyntax declaration,
        TypeDeclarationSyntax[] declarations, IMethodSymbol? constructor)
    {
        var isRecord = symbol.IsRecord;
        var isStruct = symbol.TypeKind == TypeKind.Struct;
        var isReadOnly = symbol.IsReadOnly;
        var isPartial = declarations.Length > 0 && declarations.All(IsPartial);
        var hasOnePositionalParameter = HasOnePositionalParameter(declaration);
        var hasValueConstructor = constructor is not null;
        var isTopLevelNonGeneric = symbol.ContainingType is null && symbol.TypeParameters.Length == 0;

        if (!isRecord)
        {
            return false;
        }
        if (!isStruct)
        {
            return false;
        }
        if (!isReadOnly)
        {
            return false;
        }
        if (!isPartial)
        {
            return false;
        }
        if (!hasOnePositionalParameter)
        {
            return false;
        }

        if (!hasValueConstructor)
        {
            return false;
        }

        return isTopLevelNonGeneric;
    }

    private static bool HasOnePositionalParameter(TypeDeclarationSyntax declaration)
    {
        if (declaration is not RecordDeclarationSyntax record)
        {
            return false;
        }
        if (!record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword))
        {
            return false;
        }

        if (record.ParameterList?.Parameters.Count != 1)
        {
            return false;
        }

        return true;
    }

    private static void Generate(SourceProductionContext context, WrapperInfo info)
    {
        if (!info.Valid)
        {
            ReportInvalidWrapper(context, info);
            return;
        }
        if (info.Constructor is null)
        {
            ReportInvalidWrapper(context, info);
            return;
        }

        var valueType = info.Constructor.Parameters[0].Type;
        var sentinel = GetSentinel(context, info, valueType);
        if (info.SentinelName is not null)
        {
            if (sentinel is null)
            {
                return;
            }
        }

        if (!IsValidOptional(context, info))
        {
            return;
        }

        var wrapperSource = BuildWrapperSource(
            wrapper: info.Symbol,
            valueType: valueType);
        var hintName = $"{info.Symbol.Name}.Wrapper.g.cs";
        var sourceText = SourceText.From(wrapperSource, Encoding.UTF8);
        context.AddSource(hintName: hintName, sourceText: sourceText);
        if (info.OptionalType is not null)
        {
            var optionalSource = BuildOptionalSource(
                wrapper: info.Symbol,
                optionalType: info.OptionalType,
                valueTypeName: valueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                sentinel: sentinel);
            var optionalHintName = $"{info.OptionalType.Name}.OptionalWrapper.g.cs";
            var optionalSourceText = SourceText.From(optionalSource, Encoding.UTF8);
            context.AddSource(hintName: optionalHintName, sourceText: optionalSourceText);
        }
    }

    private static void ReportInvalidWrapper(SourceProductionContext context, WrapperInfo info)
    {
        var location = info.Declaration.Identifier.GetLocation();
        var arguments = new object[] { info.Symbol.Name };
        var diagnostic = Diagnostic.Create(InvalidWrapper, location, arguments);
        context.ReportDiagnostic(diagnostic);
    }

    private static ISymbol? GetSentinel(SourceProductionContext context, WrapperInfo info, ITypeSymbol valueType)
    {
        if (info.SentinelName is null)
        {
            return null;
        }

        var member = info.Symbol.GetMembers(info.SentinelName)
            .FirstOrDefault(candidate => IsValidSentinel(candidate, valueType));
        if (member is not null)
        {
            return member;
        }

        var location = info.Declaration.Identifier.GetLocation();
        var arguments = new object[] { info.SentinelName, valueType.ToDisplayString() };
        var diagnostic = Diagnostic.Create(InvalidSentinel, location, arguments);
        context.ReportDiagnostic(diagnostic);
        return null;
    }

    private static bool IsValidSentinel(ISymbol member, ITypeSymbol valueType)
    {
        var memberType = member switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol property => property.Type,
            _ => null,
        };
        var isStaticFieldOrProperty = member.IsStatic && member is IFieldSymbol or IPropertySymbol;
        var hasMatchingType = SymbolEqualityComparer.Default.Equals(memberType, valueType);

        return isStaticFieldOrProperty && hasMatchingType;
    }

    private static bool IsValidOptional(SourceProductionContext context, WrapperInfo info)
    {
        if (info.OptionalType is null)
        {
            return true;
        }

        var declarations = info.OptionalType.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .ToArray();
        var isPartialRecord = IsPartialReadOnlyRecord(info.OptionalType, declarations);
        var hasNoPrimaryConstructor = HasNoPrimaryConstructor(declarations);
        var isTopLevelNonGeneric = info.OptionalType.ContainingType is null
            && info.OptionalType.TypeParameters.Length == 0;
        var hasConflicts = HasOptionalMemberConflicts(info.OptionalType);
        if (!isPartialRecord)
        {
            ReportInvalidOptional(context, info);
            return false;
        }
        if (!hasNoPrimaryConstructor)
        {
            ReportInvalidOptional(context, info);
            return false;
        }
        if (!isTopLevelNonGeneric)
        {
            ReportInvalidOptional(context, info);
            return false;
        }
        if (hasConflicts)
        {
            ReportInvalidOptional(context, info);
            return false;
        }

        return true;
    }

    private static void ReportInvalidOptional(SourceProductionContext context, WrapperInfo info)
    {
        var location = info.Declaration.Identifier.GetLocation();
        var arguments = new object[] { info.OptionalType!.Name };
        var diagnostic = Diagnostic.Create(InvalidOptional, location, arguments);
        context.ReportDiagnostic(diagnostic);
    }

    private static bool HasNoPrimaryConstructor(TypeDeclarationSyntax[] declarations)
    {
        foreach (var declaration in declarations)
        {
            if (declaration is RecordDeclarationSyntax record && record.ParameterList is not null)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPartialReadOnlyRecord(INamedTypeSymbol symbol, TypeDeclarationSyntax[] declarations)
    {
        if (!symbol.IsRecord)
        {
            return false;
        }
        if (symbol.TypeKind != TypeKind.Struct)
        {
            return false;
        }
        if (!symbol.IsReadOnly)
        {
            return false;
        }
        if (declarations.Length == 0)
        {
            return false;
        }

        if (!declarations.All(IsPartial))
        {
            return false;
        }

        return true;
    }

    private static bool HasOptionalMemberConflicts(INamedTypeSymbol optionalType)
    {
        string[] generatedNames = ["Value", "HasValue", "Null", "ValueOrThrow", "TryGetValue", "ToString"];
        return optionalType.GetMembers()
            .Any(member => !member.IsImplicitlyDeclared
                && generatedNames.Contains(member.Name, StringComparer.Ordinal));
    }

    private static string BuildWrapperSource(INamedTypeSymbol wrapper, ITypeSymbol valueType)
    {
        var namespaceDeclaration = wrapper.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : $"namespace {wrapper.ContainingNamespace.ToDisplayString()};";
        var wrapperName = wrapper.Name;
        var wrapperType = wrapper.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var valueTypeName = valueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var wrapperAccessibility = GetAccessibility(wrapper);
        var formattingInterface = GetFormattingInterface(valueType);
        var formattingMembers = GetFormattingMembers(valueType, formattingInterface);
        var toStringExpression = GetToStringExpression(valueType);
        return $$"""
            // <auto-generated/>
            #nullable enable
            {{namespaceDeclaration}}

            {{wrapperAccessibility}} readonly partial record struct {{wrapperName}}{{formattingInterface}}
            {
                public override string ToString() => {{toStringExpression}};
            {{formattingMembers}}
                public static explicit operator {{valueTypeName}}({{wrapperType}} value) => value.Value;
                public static explicit operator {{wrapperType}}({{valueTypeName}} value) => new(value);
            }

            """;
    }

    private static string BuildOptionalSource(INamedTypeSymbol wrapper, INamedTypeSymbol optionalType,
        string valueTypeName, ISymbol? sentinel)
    {
        var wrapperType = wrapper.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var optionalName = optionalType.Name;
        var optionalTypeName = optionalType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var accessibility = GetAccessibility(optionalType);
        var namespaceDeclaration = optionalType.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : $"namespace {optionalType.ContainingNamespace.ToDisplayString()};";
        var sentinelExpression = sentinel is null
            ? $"default({valueTypeName})"
            : $"{wrapperType}.{sentinel.Name}";

        return $$"""
            // <auto-generated/>
            #nullable enable
            {{namespaceDeclaration}}

            {{accessibility}} readonly partial record struct {{optionalName}}({{valueTypeName}} Value)
            {
                public bool HasValue => !global::System.Collections.Generic.EqualityComparer<{{valueTypeName}}>.Default.Equals(Value, {{sentinelExpression}});
                public static {{optionalTypeName}} Null => new({{sentinelExpression}});
                public {{wrapperType}} ValueOrThrow => HasValue ? new(Value) : throw new global::System.InvalidOperationException();
                public bool TryGetValue(out {{wrapperType}} value)
                {
                    if (!HasValue)
                    {
                        value = default;
                        return false;
                    }
                    value = new(Value);
                    return true;
                }
                public static implicit operator {{optionalTypeName}}({{wrapperType}} value) => new(value.Value);
                public static explicit operator {{wrapperType}}({{optionalTypeName}} value) => value.ValueOrThrow;
                public override string ToString() => HasValue ? new {{wrapperType}}(Value).ToString() : string.Empty;
            }
            """;
    }

    private static string GetFormattingInterface(ITypeSymbol valueType)
    {
        var implementsSpanFormattable = Implements(valueType, "System.ISpanFormattable");
        var implementsFormattable = Implements(valueType, "System.IFormattable");
        if (implementsSpanFormattable)
        {
            return " : global::System.ISpanFormattable";
        }
        if (implementsFormattable)
        {
            return " : global::System.IFormattable";
        }
        return string.Empty;
    }

    private static string GetFormattingMembers(ITypeSymbol valueType, string formattingInterface)
    {
        if (formattingInterface.IndexOf("ISpanFormattable", StringComparison.Ordinal) >= 0)
        {
            return """
                    public string ToString(string? format, global::System.IFormatProvider? formatProvider) => Value.ToString(format, formatProvider);
                    public bool TryFormat(global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider) => Value.TryFormat(destination, out charsWritten, format, provider);
                """;
        }
        if (formattingInterface.IndexOf("IFormattable", StringComparison.Ordinal) >= 0)
        {
            return """
                    public string ToString(string? format, global::System.IFormatProvider? formatProvider) => ((global::System.IFormattable) Value).ToString(format, formatProvider) ?? string.Empty;
                """;
        }
        return string.Empty;
    }

    private static string GetToStringExpression(ITypeSymbol valueType)
    {
        if (valueType.SpecialType == SpecialType.System_String)
        {
            return "Value ?? string.Empty";
        }
        if (valueType.IsReferenceType)
        {
            return "Value is null ? string.Empty : Value.ToString()!";
        }
        return "Value.ToString()!";
    }

    private static bool Implements(ITypeSymbol type, string interfaceName)
    {
        return type.AllInterfaces.Any(candidate => candidate.ToDisplayString() == interfaceName)
            || type.ToDisplayString() == interfaceName;
    }

    private static INamedTypeSymbol? GetNamedType(AttributeData attribute, string name)
    {
        var argument = attribute.NamedArguments.FirstOrDefault(pair => pair.Key == name);
        return argument.Value.Value as INamedTypeSymbol;
    }

    private static string? GetString(AttributeData attribute, string name)
    {
        var argument = attribute.NamedArguments.FirstOrDefault(pair => pair.Key == name);
        return argument.Value.Value as string;
    }

    private static bool IsPartial(TypeDeclarationSyntax declaration)
    {
        return declaration.Modifiers.Any(SyntaxKind.PartialKeyword);
    }

    private static string GetAccessibility(INamedTypeSymbol symbol)
    {
        return symbol.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "internal",
        };
    }

    private sealed record WrapperInfo(INamedTypeSymbol Symbol, TypeDeclarationSyntax Declaration,
        IMethodSymbol? Constructor, bool Valid, INamedTypeSymbol? OptionalType, string? SentinelName);
}
