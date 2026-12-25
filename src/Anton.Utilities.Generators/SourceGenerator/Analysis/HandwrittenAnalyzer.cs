using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>Finds classes that implement one of the interfaces themselves.</summary>
internal sealed class HandwrittenAnalyzer(Compilation compilation, DiagnosticBag diagnostics)
{
    private static readonly ImmutableArray<string> ServiceNames =
    [
        RuntimeNames.Merger,
        RuntimeNames.BasicOperations,
        RuntimeNames.KeyComparer,
        RuntimeNames.DataMapper,
    ];

    private readonly Dictionary<INamedTypeSymbol, INamedTypeSymbol> _implementations =
        new(SymbolEqualityComparer.Default);

    public ImmutableArray<HandwrittenModel> Analyze(IEnumerable<INamedTypeSymbol> types)
    {
        var ret = ImmutableArray.CreateBuilder<HandwrittenModel>();
        foreach (var type in types)
        {
            bool canImplement = type is { TypeKind: TypeKind.Class, IsAbstract: false };
            if (!canImplement)
            {
                continue;
            }

            // The compiler reports types that don't exist.
            var services = type.AllInterfaces
                .Where(IsService)
                .Where(HasTypes);
            foreach (var service in services)
            {
                if (IsUsable(type: type, service: service))
                {
                    ret.Add(new(Service: service, Implementation: type));
                }
            }
        }
        return ret.ToImmutable();
    }

    private static bool HasTypes(INamedTypeSymbol service)
    {
        return service.TypeArguments.All(x => !x.IsIncomplete());
    }

    private static bool IsService(INamedTypeSymbol type)
    {
        return ServiceNames.Any(type.OriginalDefinition.HasMetadataName);
    }

    private bool IsUsable(INamedTypeSymbol type, INamedTypeSymbol service)
    {
        string? problem = null;
        bool isGeneric = type.IsGenericType || type.ContainingType is { IsGenericType: true };
        if (isGeneric)
        {
            problem = "it is generic";
        }
        else if (!compilation.IsAccessible(type))
        {
            problem = "it isn't accessible";
        }
        else if (service.TypeArguments[0].TryGetNullableValue(out var value))
        {
            problem = $"it is for '{value.Name}?'; implement the interface for '{value.Name}'";
        }
        else if (!type.HasInstance(compilation))
        {
            problem = "generated code can't create it; add a constructor without parameters, or a static 'Instance'";
        }

        if (problem is not null)
        {
            diagnostics.Report(
                descriptor: Diagnostics.HandwrittenNotUsable,
                symbol: type,
                arguments: problem);
            return false;
        }

        if (!_implementations.TryGetValue(key: service, value: out var other))
        {
            _implementations.Add(key: service, value: type);
            return true;
        }

        diagnostics.Report(
            descriptor: Diagnostics.HandwrittenDuplicate,
            symbol: type,
            arguments:
            [
                DiagnosticBag.DisplayName(other),
                service.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
            ]);
        return false;
    }
}
