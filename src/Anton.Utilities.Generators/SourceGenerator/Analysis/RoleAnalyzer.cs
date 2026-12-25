using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Finds the methods that replace generated parts of a type.</summary>
internal sealed class RoleAnalyzer(Compilation compilation, DiagnosticBag diagnostics)
{
    private static readonly ImmutableArray<string> RoleAttributes =
    [
        RuntimeNames.Merge,
        RuntimeNames.Copy,
        RuntimeNames.Empty,
        RuntimeNames.Reset,
        RuntimeNames.Validate,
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
            attribute: RuntimeNames.Merge,
            fits: x => IsMerge(method: x, type: type),
            expected: $"'static {name} Merge({name} from, {name}? into)' or '{name} Merge({name}? into)', which can also take an OperationContext");
        var copy = Find(
            type: type,
            attribute: RuntimeNames.Copy,
            fits: x => IsCopy(method: x, type: type),
            expected: $"'static {name} Copy({name} from)' or '{name} Copy()'");
        var empty = Find(
            type: type,
            attribute: RuntimeNames.Empty,
            fits: x => IsEmpty(method: x, type: type),
            expected: $"'static {name} Empty()'");
        var reset = Find(
            type: type,
            attribute: RuntimeNames.Reset,
            fits: x => IsReset(method: x, type: type),
            expected: $"'static {name} Reset({name} item)', '{name} Reset()' or 'void Reset()'");
        var validate = Find(
            type: type,
            attribute: RuntimeNames.Validate,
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

    /// <summary>Methods that merge a type which is only built would never run either.</summary>
    public void ReportUnusedOperations(INamedTypeSymbol type)
    {
        foreach (var (method, attribute) in RolesOf(type))
        {
            if (attribute != RuntimeNames.Validate)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.RoleHasNoEffect,
                    symbol: method,
                    arguments: $"nothing merges '{type.Name}'; put [GenerateOperations] on it");
            }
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
        int start = attribute.LastIndexOf('.') + 1;
        return attribute
            .Substring(start)
            .Replace(oldValue: "Attribute", newValue: "");
    }

    private static bool IsMerge(IMethodSymbol method, INamedTypeSymbol type)
    {
        if (!method.ReturnType.Is(type))
        {
            return false;
        }

        var parameters = method.ParametersWithoutContext();
        bool isMerge = method.IsStatic
            ? AreOf(parameters, type, type)
            : AreOf(parameters, type);
        return isMerge;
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
        return AreOf(method.Parameters, types);
    }

    private static bool AreOf(ImmutableArray<IParameterSymbol> parameters, params ITypeSymbol[] types)
    {
        if (parameters.Length != types.Length)
        {
            return false;
        }

        for (int i = 0; i < types.Length; i++)
        {
            var parameter = parameters[i];
            if (parameter.RefKind != RefKind.None || !parameter.Type.Is(types[i]))
            {
                return false;
            }
        }
        return true;
    }
}
