using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Finds the methods that replace generated parts of a type.</summary>
internal sealed class RoleAnalyzer(Compilation compilation, DiagnosticBag diagnostics)
{
    private static readonly ImmutableArray<string> RoleAttributes =
    [
        LayeredDataNames.Merge,
        LayeredDataNames.Copy,
        LayeredDataNames.Empty,
        LayeredDataNames.Reset,
        LayeredDataNames.Validate,
    ];

    /// <param name="hasGeneratedBuilt">
    /// Whether there is a class to validate. Without one the method is reported as unused.
    /// </param>
    public RoleMethods Analyze(INamedTypeSymbol type, bool hasGeneratedBuilt)
    {
        ReportInherited(type);
        string name = type.Name;
        var merge = Find(
            type: type,
            attribute: LayeredDataNames.Merge,
            fits: x => IsMerge(method: x, type: type),
            expected: $"'static {name} Merge({name} from, {name}? into)' or '{name} Merge({name}? into)'");
        var copy = Find(
            type: type,
            attribute: LayeredDataNames.Copy,
            fits: x => IsCopy(method: x, type: type),
            expected: $"'static {name} Copy({name} from)' or '{name} Copy()'");
        var empty = Find(
            type: type,
            attribute: LayeredDataNames.Empty,
            fits: x => IsEmpty(method: x, type: type),
            expected: $"'static {name} Empty()'");
        var reset = Find(
            type: type,
            attribute: LayeredDataNames.Reset,
            fits: x => IsReset(method: x, type: type),
            expected: $"'static {name} Reset({name} item)', '{name} Reset()' or 'void Reset()'");
        var validate = Find(
            type: type,
            attribute: LayeredDataNames.Validate,
            fits: x => !hasGeneratedBuilt || IsValidate(method: x, type: type),
            expected: $"'static void Validate(Built{name} built)' or 'static IEnumerable<string> Validate(Built{name} built)'");
        return new(
            Merge: merge,
            Copy: copy,
            Empty: empty,
            Reset: reset,
            Validate: validate);
    }

    /// <summary>Methods of immutable types would never run.</summary>
    public void ReportUnused(INamedTypeSymbol type)
    {
        foreach (var (method, _) in RolesOf(type))
        {
            diagnostics.Report(
                descriptor: Diagnostics.RoleHasNoEffect,
                symbol: method,
                arguments: $"values of '{type.Name}' are immutable, so they are only replaced");
        }
    }

    private void ReportInherited(INamedTypeSymbol type)
    {
        foreach (var (method, attribute) in type.SelfAndBases()
            .Skip(1)
            .SelectMany(RolesOf))
        {
            bool isReplaced = RolesOf(type).Any(x => x.Attribute == attribute);
            if (!isReplaced)
            {
                diagnostics.ReportAt(
                    descriptor: Diagnostics.RoleHasNoEffect,
                    symbol: type,
                    arguments:
                    [
                        DiagnosticBag.DisplayName(method),
                        $"'{type.Name}' needs a method of its own",
                    ]);
            }
        }
    }

    private readonly record struct RoleMethod(IMethodSymbol Method, string Attribute);

    private static IEnumerable<RoleMethod> RolesOf(INamedTypeSymbol type)
    {
        return
            from method in type.Methods()
            from attribute in RoleAttributes
            where method.HasAttribute(attribute)
            select new RoleMethod(Method: method, Attribute: attribute);
    }

    private IMethodSymbol? Find(
        INamedTypeSymbol type,
        string attribute,
        Func<IMethodSymbol, bool> fits,
        string expected)
    {
        var methods = type
            .Methods()
            .Where(x => x.HasAttribute(attribute))
            .ToArray();
        if (methods.Length > 1)
        {
            string role = ShortName(attribute);
            diagnostics.Report(
                descriptor: Diagnostics.DuplicateRole,
                symbol: type,
                arguments: $"[{role}] method");
        }

        IMethodSymbol? ret = null;
        foreach (var method in methods)
        {
            if (!compilation.IsAccessible(method))
            {
                diagnostics.Report(descriptor: Diagnostics.RoleNotAccessible, symbol: method);
                continue;
            }

            if (method.IsGenericMethod || !fits(method))
            {
                diagnostics.Report(
                    descriptor: Diagnostics.RoleSignature,
                    symbol: method,
                    arguments: expected);
                continue;
            }
            ret ??= method;
        }
        return ret;
    }

    private static string ShortName(string attribute)
    {
        return attribute
            .Substring(LayeredDataNames.Namespace.Length + 1)
            .Replace(oldValue: "Attribute", newValue: "");
    }

    private static bool IsMerge(IMethodSymbol method, INamedTypeSymbol type)
    {
        if (!method.ReturnType.Is(type))
        {
            return false;
        }

        if (method.IsStatic)
        {
            if (HasParameters(method, type, type))
            {
                return true;
            }

            return false;
        }

        if (HasParameters(method, type))
        {
            return true;
        }

        return false;
    }

    private static bool IsCopy(IMethodSymbol method, INamedTypeSymbol type)
    {
        if (!method.ReturnType.Is(type))
        {
            return false;
        }

        if (method.IsStatic)
        {
            if (HasParameters(method, type))
            {
                return true;
            }

            return false;
        }

        if (HasParameters(method))
        {
            return true;
        }

        return false;
    }

    private static bool IsEmpty(IMethodSymbol method, INamedTypeSymbol type)
    {
        bool returnsType = method.IsStatic && method.ReturnType.Is(type);
        return returnsType && HasParameters(method);
    }

    private static bool IsReset(IMethodSymbol method, INamedTypeSymbol type)
    {
        if (method.IsStatic)
        {
            bool returnsNew = method.ReturnType.Is(type);
            if (returnsNew && HasParameters(method, type))
            {
                return true;
            }

            return false;
        }

        bool returnsItem = method.ReturnsVoid || method.ReturnType.Is(type);
        if (returnsItem && HasParameters(method))
        {
            return true;
        }

        return false;
    }

    private static bool IsValidate(IMethodSymbol method, INamedTypeSymbol type)
    {
        bool isStaticWithOneParameter = method is { IsStatic: true, Parameters: [{ RefKind: RefKind.None }] };
        if (!isStaticWithOneParameter)
        {
            return false;
        }

        // The generated class isn't in the compilation yet, so only its name is known.
        bool takesBuilt = method.Parameters[0].Type.Name == LayeredTypes.BuiltIdentifier(type);
        bool returnsFailures = method.ReturnsVoid || IsStrings(method.ReturnType);
        if (takesBuilt && returnsFailures)
        {
            return true;
        }

        return false;
    }

    private static bool IsStrings(ITypeSymbol type)
    {
        return type.AllInterfaces
            .Concat([type])
            .OfType<INamedTypeSymbol>()
            .Any(x =>
            {
                if (x.OriginalDefinition.SpecialType != SpecialType.System_Collections_Generic_IEnumerable_T)
                {
                    return false;
                }
                if (x.TypeArguments[0].SpecialType != SpecialType.System_String)
                {
                    return false;
                }
                return true;
            });
    }

    private static bool HasParameters(IMethodSymbol method, params ITypeSymbol[] types)
    {
        if (method.Parameters.Length != types.Length)
        {
            return false;
        }

        if (method.Parameters
           .Zip(second: types, resultSelector: (x, type) => x.RefKind == RefKind.None && x.Type.Is(type))
           .All(x => x))
        {
            return true;
        }

        return false;
    }
}
