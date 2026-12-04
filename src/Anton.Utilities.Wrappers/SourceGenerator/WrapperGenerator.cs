using System.Text;
using System.Text.RegularExpressions;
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
        messageFormat: "Null sentinel member '{0}' must be an accessible static field or property of type '{1}' on the wrapper",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedWrapper = new(
        id: "AUW0004",
        title: "Unsupported wrapper declaration",
        messageFormat: "Wrapper '{0}' cannot be nested or generic; wrappers must be top-level and non-generic",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedValueType = new(
        id: "AUW0005",
        title: "Unsupported wrapper value type",
        messageFormat: "Wrapper value type '{0}' cannot be used with generated conversions",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var wrappers = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, cancellationToken) => GetWrapper(attributeContext, cancellationToken));

        context.RegisterSourceOutput(wrappers, static (productionContext, info) =>
        {
            Emit(productionContext, info);
        });
    }

    private static WrapperInfo GetWrapper(
        GeneratorAttributeSyntaxContext context,
        CancellationToken cancellationToken)
    {
        var symbol = (INamedTypeSymbol) context.TargetSymbol;
        var declaration = (TypeDeclarationSyntax) context.TargetNode;
        var constructor = symbol.InstanceConstructors.FirstOrDefault(IsValueConstructor);
        var declarations = symbol.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax(cancellationToken))
            .OfType<TypeDeclarationSyntax>()
            .ToArray();
        var attribute = context.Attributes[0];
        var optionalType = GetNamedType(attribute, "OptionalType");
        var sentinelName = GetString(attribute, "NullSentinelMember");

        if (symbol.ContainingType is not null || symbol.TypeParameters.Length != 0)
        {
            return WrapperInfo.Invalid(CreateDiagnostic(
                UnsupportedWrapper,
                declaration,
                symbol.Name));
        }

        if (!IsValidWrapper(symbol, declaration, declarations, constructor))
        {
            return WrapperInfo.Invalid(CreateDiagnostic(InvalidWrapper, declaration, symbol.Name));
        }

        var valueType = constructor!.Parameters[0].Type;
        if (valueType.SpecialType == SpecialType.System_Object || valueType.TypeKind == TypeKind.Interface)
        {
            var unsupportedType = valueType.ToDisplayString();
            return WrapperInfo.Invalid(CreateDiagnostic(UnsupportedValueType, declaration, unsupportedType));
        }
        var sentinel = FindSentinel(symbol, sentinelName, valueType);
        if (sentinelName is not null && sentinel is null)
        {
            var valueTypeDisplay = valueType.ToDisplayString();
            return WrapperInfo.Invalid(CreateDiagnostic(
                InvalidSentinel,
                declaration,
                sentinelName,
                valueTypeDisplay));
        }

        if (!IsValidOptional(optionalType, cancellationToken, out var optionalDiagnostic))
        {
            var diagnostic = CreateDiagnostic(
                InvalidOptional,
                declaration,
                optionalDiagnostic!);
            return WrapperInfo.Invalid(diagnostic);
        }

        if (optionalType is not null
            && IsOptionalTypeReused(
                compilation: context.SemanticModel.Compilation,
                wrapper: symbol,
                optionalType: optionalType,
                cancellationToken: cancellationToken))
        {
            return WrapperInfo.Invalid(CreateDiagnostic(InvalidOptional, declaration, optionalType.Name));
        }

        var wrapperSource = BuildWrapperSource(symbol, valueType);
        var wrapperTypeHintName = GetHintTypeName(symbol);
        var wrapperHintName = $"{wrapperTypeHintName}.Wrapper.g.cs";
        string? optionalSource = null;
        string? optionalHintName = null;
        if (optionalType is not null)
        {
            var valueTypeName = GetTypeName(valueType);
            optionalSource = BuildOptionalSource(
                wrapper: symbol,
                optionalType: optionalType,
                valueTypeName: valueTypeName,
                valueTypeIsReference: valueType.IsReferenceType,
                sentinel: sentinel);
            var optionalTypeHintName = GetHintTypeName(optionalType);
            optionalHintName = $"{optionalTypeHintName}.OptionalWrapper.g.cs";
        }

        return new WrapperInfo(
            WrapperHintName: wrapperHintName,
            WrapperSource: wrapperSource,
            OptionalHintName: optionalHintName,
            OptionalSource: optionalSource,
            Diagnostic: null);
    }

    private static DiagnosticData CreateDiagnostic(
        DiagnosticDescriptor descriptor,
        TypeDeclarationSyntax declaration,
        params string[] arguments)
    {
        var location = declaration.Identifier.GetLocation();
        var lineSpan = location.GetLineSpan();
        var span = location.SourceSpan;
        var message = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            descriptor.MessageFormat.ToString(),
            arguments);
        return new DiagnosticData(
            Id: descriptor.Id,
            Message: message,
            Path: location.SourceTree?.FilePath ?? string.Empty,
            Start: span.Start,
            Length: span.Length,
            StartLine: lineSpan.StartLinePosition.Line,
            StartCharacter: lineSpan.StartLinePosition.Character,
            EndLine: lineSpan.EndLinePosition.Line,
            EndCharacter: lineSpan.EndLinePosition.Character);
    }

    private static string GetHintTypeName(INamedTypeSymbol symbol)
    {
        var qualifiedName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var builder = new StringBuilder(qualifiedName.Length);
        foreach (var character in qualifiedName)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
            else
            {
                builder.Append('_');
                builder.Append(((int) character).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                builder.Append('_');
            }
        }

        return builder.ToString();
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
        var hasOnePositionalParameter = declarations.Any(HasOnePositionalParameter);
        var hasValueConstructor = constructor is not null;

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

        return true;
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

    private static void Emit(SourceProductionContext context, WrapperInfo info)
    {
        if (info.Diagnostic is { } diagnosticData)
        {
            var template = diagnosticData.Id switch
            {
                "AUW0001" => InvalidWrapper,
                "AUW0002" => InvalidOptional,
                "AUW0003" => InvalidSentinel,
                "AUW0004" => UnsupportedWrapper,
                "AUW0005" => UnsupportedValueType,
                _ => throw new InvalidOperationException("Unexpected diagnostic id."),
            };
            var descriptor = new DiagnosticDescriptor(
                id: template.Id,
                title: template.Title,
                messageFormat: diagnosticData.Message,
                category: template.Category,
                defaultSeverity: template.DefaultSeverity,
                isEnabledByDefault: template.IsEnabledByDefault);
            var sourceSpan = new TextSpan(start: diagnosticData.Start, length: diagnosticData.Length);
            var startPosition = new LinePosition(
                line: diagnosticData.StartLine,
                character: diagnosticData.StartCharacter);
            var endPosition = new LinePosition(
                line: diagnosticData.EndLine,
                character: diagnosticData.EndCharacter);
            var linePositionSpan = new LinePositionSpan(
                start: startPosition,
                end: endPosition);
            var location = Location.Create(
                diagnosticData.Path,
                sourceSpan,
                linePositionSpan);
            context.ReportDiagnostic(Diagnostic.Create(descriptor, location));
            return;
        }
        context.AddSource(
            hintName: info.WrapperHintName!,
            sourceText: SourceText.From(info.WrapperSource!, Encoding.UTF8));
        if (info.OptionalSource is not null)
        {
            context.AddSource(
                hintName: info.OptionalHintName!,
                sourceText: SourceText.From(info.OptionalSource, Encoding.UTF8));
        }
    }

    private static ISymbol? FindSentinel(
        INamedTypeSymbol wrapper,
        string? sentinelName,
        ITypeSymbol valueType)
    {
        if (sentinelName is null)
        {
            return null;
        }

        var members = wrapper.GetMembers(sentinelName);
        var sentinel = members.FirstOrDefault(candidate => IsValidSentinel(candidate, valueType));
        if (sentinel is not null)
        {
            return sentinel;
        }

        return null;
    }

    private static bool IsValidSentinel(ISymbol member, ITypeSymbol valueType)
    {
        var memberType = member switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol propertySymbol => propertySymbol.Type,
            _ => null,
        };
        var stableField = member is IFieldSymbol { IsConst: true } or IFieldSymbol { IsReadOnly: true };
        var stableProperty = member is IPropertySymbol
        {
            IsReadOnly: true,
            GetMethod: { IsStatic: true },
        };
        var isStaticFieldOrProperty = member.IsStatic && (stableField || stableProperty);
        var hasMatchingType = SymbolEqualityComparer.Default.Equals(memberType, valueType);
        var isAccessible = member.DeclaredAccessibility is Accessibility.Public
            or Accessibility.Internal
            or Accessibility.ProtectedOrInternal;
        if (member is IPropertySymbol property)
        {
            isAccessible &= property.GetMethod?.DeclaredAccessibility is Accessibility.Public
                or Accessibility.Internal
                or Accessibility.ProtectedOrInternal;
        }

        return isStaticFieldOrProperty && hasMatchingType && isAccessible;
    }

    private static bool IsValidOptional(
        INamedTypeSymbol? optionalType,
        CancellationToken cancellationToken,
        out string? diagnosticName)
    {
        diagnosticName = null;
        if (optionalType is null)
        {
            return true;
        }

        var declarations = optionalType.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax(cancellationToken))
            .OfType<TypeDeclarationSyntax>()
            .ToArray();
        var isPartialRecord = IsPartialReadOnlyRecord(optionalType, declarations);
        var hasNoPrimaryConstructor = HasNoPrimaryConstructor(declarations);
        var isTopLevelNonGeneric = optionalType.ContainingType is null
            && optionalType.TypeParameters.Length == 0;
        var hasConflicts = HasOptionalMemberConflicts(optionalType);
        if (!isPartialRecord)
        {
            diagnosticName = optionalType.Name;
        }
        else if (!hasNoPrimaryConstructor)
        {
            diagnosticName = optionalType.Name;
        }
        else if (!isTopLevelNonGeneric)
        {
            diagnosticName = optionalType.Name;
        }
        else if (hasConflicts)
        {
            diagnosticName = optionalType.Name;
        }

        if (diagnosticName is null)
        {
            return true;
        }

        return false;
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

    private static bool IsOptionalTypeReused(
        Compilation compilation,
        INamedTypeSymbol wrapper,
        INamedTypeSymbol optionalType,
        CancellationToken cancellationToken)
    {
        foreach (var syntaxTree in compilation.SyntaxTrees)
        {
            var root = syntaxTree.GetRoot(cancellationToken);
            var semanticModel = compilation.GetSemanticModel(syntaxTree);
            foreach (var declaration in root.DescendantNodes()
                .OfType<TypeDeclarationSyntax>())
            {
                if (semanticModel.GetDeclaredSymbol(declaration, cancellationToken)
                    is not INamedTypeSymbol candidate
                    || SymbolEqualityComparer.Default.Equals(candidate, wrapper))
                {
                    continue;
                }

                foreach (var attribute in candidate.GetAttributes())
                {
                    if (attribute.AttributeClass?.ToDisplayString() != AttributeName)
                    {
                        continue;
                    }

                    var candidateOptional = GetNamedType(attribute, "OptionalType");
                    if (SymbolEqualityComparer.Default.Equals(candidateOptional, optionalType))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static string BuildWrapperSource(INamedTypeSymbol wrapper, ITypeSymbol valueType)
    {
        var namespaceDeclaration = wrapper.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : $"namespace {wrapper.ContainingNamespace.ToDisplayString()};";
        var wrapperName = EscapeIdentifier(wrapper.Name);
        var wrapperType = GetTypeName(wrapper);
        var valueTypeName = GetTypeName(valueType);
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
        string valueTypeName, bool valueTypeIsReference, ISymbol? sentinel)
    {
        var wrapperType = GetTypeName(wrapper);
        var optionalName = EscapeIdentifier(optionalType.Name);
        var optionalTypeName = GetTypeName(optionalType);
        var accessibility = GetAccessibility(optionalType);
        var namespaceDeclaration = optionalType.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : $"namespace {optionalType.ContainingNamespace.ToDisplayString()};";
        var defaultSentinelSuffix = valueTypeIsReference ? "!" : string.Empty;
        var sentinelExpression = sentinel is null
            ? $"default({valueTypeName}){defaultSentinelSuffix}"
            : $"{wrapperType}.{EscapeIdentifier(sentinel.Name)}";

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
                    public string ToString(string? format, global::System.IFormatProvider? formatProvider) => ((global::System.IFormattable) Value).ToString(format, formatProvider) ?? string.Empty;
                    public bool TryFormat(global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider) => TryFormatValue(Value, destination, out charsWritten, format, provider);
                    private static bool TryFormatValue<T>(T value, global::System.Span<char> destination, out int charsWritten, global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider) where T : global::System.ISpanFormattable => value.TryFormat(destination, out charsWritten, format, provider);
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

    private static string GetTypeName(ITypeSymbol type)
    {
        var formatOptions = SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
            | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers;
        var format = SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(formatOptions);
        var displayName = type.ToDisplayString(format);
        return Regex.Replace(
            input: displayName,
            pattern: @"\b[A-Za-z_]\w*\b",
            evaluator: match => EscapeDisplayIdentifier(match, displayName));
    }

    private static string EscapeDisplayIdentifier(Match match, string displayName)
    {
        if (match.Value == "global")
        {
            int suffixStart = match.Index + match.Length;
            if (suffixStart < displayName.Length
                && displayName.Substring(startIndex: suffixStart)
                    .StartsWith("::", StringComparison.Ordinal))
            {
                return match.Value;
            }
        }

        if (match.Value is "bool" or "byte" or "sbyte" or "char" or "decimal" or "double"
            or "float" or "int" or "uint" or "long" or "ulong" or "short" or "ushort"
            or "object" or "string" or "void")
        {
            return match.Value;
        }

        return EscapeIdentifier(match.Value);
    }

    private static string EscapeIdentifier(string name)
    {
        if (SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
            || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None)
        {
            return $"@{name}";
        }

        return name;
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

    private sealed record WrapperInfo(
        string? WrapperHintName,
        string? WrapperSource,
        string? OptionalHintName,
        string? OptionalSource,
        DiagnosticData? Diagnostic)
    {
        public static WrapperInfo Invalid(DiagnosticData diagnostic)
        {
            return new WrapperInfo(
                WrapperHintName: null,
                WrapperSource: null,
                OptionalHintName: null,
                OptionalSource: null,
                Diagnostic: diagnostic);
        }
    }

    private sealed record DiagnosticData(
        string Id,
        string Message,
        string Path,
        int Start,
        int Length,
        int StartLine,
        int StartCharacter,
        int EndLine,
        int EndCharacter);
}
