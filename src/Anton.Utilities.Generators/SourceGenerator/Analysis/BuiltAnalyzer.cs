using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Decides what the built class of a config holds, and how missing values are handled.</summary>
internal sealed class BuiltAnalyzer(
    Compilation compilation,
    LayeredTypes types,
    PropertyAnalyzer properties,
    DiagnosticBag diagnostics,
    CancellationToken cancellationToken)
{
    // They look at other members through reflection.
    private static readonly ImmutableArray<string> UnsupportedValidation =
    [
        "System.ComponentModel.DataAnnotations.CompareAttribute",
        "System.ComponentModel.DataAnnotations.CustomValidationAttribute",
    ];

    private static readonly ImmutableArray<string> MissingValueAttributes =
    [
        RuntimeNames.Optional,
        RuntimeNames.Default,
        RuntimeNames.DefaultMethod,
    ];

    /// <summary>Returns null when the class can't be generated, which is reported.</summary>
    public BuiltModel? Analyze(LayeredTypeModel source)
    {
        var type = source.Type;
        string name = LayeredTypes.BuiltIdentifier(type);
        if (source.Properties.FirstOrDefault(x => x.Name == name) is { } conflicting)
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedType,
                symbol: conflicting.Symbol,
                arguments: "the built class has the same name; rename the property");
            return null;
        }

        bool conflicts = LayeredTypes.FindBuilt(type) is { } written && !written.IsPartial(cancellationToken);
        if (conflicts)
        {
            diagnostics.Report(
                descriptor: Diagnostics.UnsupportedType,
                symbol: type,
                arguments: $"'{name}' already exists; make it partial, or write an IDataMapper that creates it");
            return null;
        }

        ReportTypeValidation(type);
        ReportHiddenParts(source);
        return new(
            Source: source,
            FullName: LayeredTypes.GeneratedBuiltName(type),
            Properties: source.Properties.Select(Analyze).ToImmutableArray());
    }

    /// <summary>Reports everything that only a generated built class would use.</summary>
    public void ReportUnused(LayeredTypeModel source, string reason)
    {
        if (source.Roles.Validate is { } validate)
        {
            Report(validate);
        }

        foreach (var property in source.Properties)
        {
            bool saysWhenMissing = MissingValueAttributes.Any(property.Symbol.HasAttribute);
            if (saysWhenMissing || property.Symbol.GetAttributes().Any(IsValidation))
            {
                Report(property.Symbol);
            }
        }
        return;

        void Report(ISymbol symbol)
        {
            diagnostics.Report(
                descriptor: Diagnostics.RoleHasNoEffect,
                symbol: symbol,
                arguments: reason);
        }
    }

    /// <summary>A public class can't show what a mapper creates when that isn't public.</summary>
    private void ReportHiddenParts(LayeredTypeModel source)
    {
        if (!source.Type.IsVisibleOutside())
        {
            return;
        }

        foreach (var property in source.Properties)
        {
            var part = property.Collection?.Item ?? property.Value;
            if (types.MapperOf(part) is { IsVisibleOutside: false } mapper)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.UnsupportedType,
                    symbol: property.Symbol,
                    arguments: $"it is public, but it is built into '{mapper.BuiltName.Replace(oldValue: "global::", newValue: "")}', which isn't; make both the same");
            }
        }
    }

    private void ReportTypeValidation(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes().Where(IsValidation))
        {
            ReportValidation(attribute: attribute, symbol: type);
        }
    }

    private BuiltPropertyModel Analyze(PropertyModel source)
    {
        var missing = MissingValueOf(source: source, defaultExpression: out string? defaultExpression);
        return new(
            Source: source,
            Missing: missing,
            Default: defaultExpression,
            ValidationAttributes: ValidationOf(source.Symbol));
    }

    private MissingValue MissingValueOf(PropertyModel source, out string? defaultExpression)
    {
        defaultExpression = null;
        var symbol = source.Symbol;
        bool isOptional = symbol.HasAttribute(RuntimeNames.Optional);
        var constant = symbol.FindAttribute(RuntimeNames.Default);
        var method = symbol.FindAttribute(RuntimeNames.DefaultMethod);
        int count = MissingValueAttributes.Count(symbol.HasAttribute);

        bool canBeMissing = source.Unset is UnsetForm.Null or UnsetForm.OptionalWrapper;
        if (!canBeMissing)
        {
            if (count > 0)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.DefaultOnSetProperty,
                    symbol: symbol,
                    arguments: ["[Optional] or a default", "it always has a value"]);
            }

            // Code without nullable checks can still leave a null.
            if (symbol.Type.IsReferenceType)
            {
                return MissingValue.Error;
            }
            return MissingValue.Impossible;
        }

        if (count > 1)
        {
            diagnostics.Report(
                descriptor: Diagnostics.DefaultOnSetProperty,
                symbol: symbol,
                arguments: ["more than one of [Optional], [Default] and [DefaultMethod]", "only one can apply"]);
        }

        // No other layer can fill the key of an item, so its null is a value like any other.
        bool isNullableKey = symbol.HasAttribute(RuntimeNames.Key) && PropertyAnalyzer.IsNullable(symbol);
        bool staysNull = isNullableKey && count == 0;
        if (isOptional || staysNull)
        {
            return MissingValue.StaysNull;
        }

        if (constant is not null)
        {
            defaultExpression = ConstantDefault(source: source, attribute: constant);
        }
        else if (method is not null)
        {
            defaultExpression = MethodDefault(source: source, attribute: method);
        }

        if (defaultExpression is null)
        {
            return MissingValue.Error;
        }
        return MissingValue.UsesDefault;
    }

    private string? ConstantDefault(PropertyModel source, AttributeData attribute)
    {
        if (attribute.ConstructorArguments is not [var value])
        {
            return null;
        }

        var target = source.Wrapper?.Value ?? source.Value;
        if (value.IsNull || !Converts(constant: value, to: target))
        {
            diagnostics.Report(
                descriptor: Diagnostics.DefaultConversion,
                symbol: source.Symbol,
                arguments: target.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
            return null;
        }

        string converted = $"({target.FullName()}) {Expressions.Constant(value)}";
        if (source.Wrapper is { } wrapper)
        {
            return $"new {wrapper.Wrapper.FullName()}({converted})";
        }
        return converted;
    }

    private bool Converts(TypedConstant constant, ITypeSymbol to)
    {
        var conversion = compilation.ClassifyConversion(source: constant.Type!, destination: to);
        if (conversion.IsUserDefined)
        {
            return false;
        }

        if (conversion.IsImplicit)
        {
            return true;
        }

        bool isExplicitNumber = conversion.IsNumeric || conversion.IsEnumeration;
        if (isExplicitNumber && ConstantConversion.KeepsValue(value: constant.Value!, target: to))
        {
            return true;
        }

        return false;
    }

    private string? MethodDefault(PropertyModel source, AttributeData attribute)
    {
        var target = source.Wrapper?.Wrapper ?? source.Value;
        string typeName = target.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var method = properties.NamedMethod(
            property: source.Symbol,
            attribute: attribute,
            fits: x => x.Parameters.IsEmpty && x.ReturnType.Is(target),
            expected: $"'static {typeName} Method()'");
        if (method is null)
        {
            return null;
        }
        return $"{method.ContainingType.FullName()}.{method.EscapedName()}()";
    }

    private ImmutableArray<string> ValidationOf(IPropertySymbol property)
    {
        var ret = ImmutableArray.CreateBuilder<string>();
        foreach (var attribute in property.GetAttributes().Where(IsValidation))
        {
            if (IsSupported(attribute))
            {
                ret.Add(Expressions.NewAttribute(attribute));
                continue;
            }
            ReportValidation(attribute: attribute, symbol: property);
        }
        return ret.ToImmutable();
    }

    private bool IsSupported(AttributeData attribute)
    {
        var type = attribute.AttributeClass!;
        if (UnsupportedValidation.Any(type.HasMetadataName) || !compilation.IsAccessible(type))
        {
            return false;
        }

        // Range(typeof(T), "1", "2") converts its limits through reflection.
        bool convertsLimits = type.HasMetadataName("System.ComponentModel.DataAnnotations.RangeAttribute")
            && attribute.ConstructorArguments is [{ Kind: TypedConstantKind.Type }, ..];
        if (!convertsLimits)
        {
            return true;
        }

        return false;
    }

    private static bool IsValidation(AttributeData attribute)
    {
        return attribute.AttributeClass is { } type
            && type.SelfAndBases()
                .Any(x => x.HasMetadataName(RuntimeNames.ValidationAttribute));
    }

    private void ReportValidation(AttributeData attribute, ISymbol symbol)
    {
        string name = attribute.AttributeClass!.Name.Replace(oldValue: "Attribute", newValue: "");
        diagnostics.ReportAt(
            descriptor: Diagnostics.ValidationAttribute,
            symbol: symbol,
            arguments: [name, DiagnosticBag.DisplayName(symbol)]);
    }
}
