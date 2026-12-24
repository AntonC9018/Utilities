using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Finds the types that this project adds to open hierarchies, its own or others'.</summary>
internal sealed class HierarchyAnalyzer(Compilation compilation, DiagnosticBag diagnostics)
{
    public ImmutableArray<HierarchyMemberModel> Members(IEnumerable<INamedTypeSymbol> types)
    {
        var ret = ImmutableArray.CreateBuilder<HierarchyMemberModel>();
        foreach (var type in types)
        {
            // Roots inside other hierarchies and other abstract types have no values themselves.
            bool hasValues = type is { TypeKind: TypeKind.Class or TypeKind.Struct, IsAbstract: false };
            if (!hasValues)
            {
                continue;
            }

            foreach (var root in LayeredTypes.HierarchyRootsOf(type))
            {
                if (IsUsable(type: type, root: root))
                {
                    ret.Add(new(Root: root, Type: type));
                }
            }
        }
        return ret.ToImmutable();
    }

    public ImmutableArray<INamedTypeSymbol> Roots(IEnumerable<INamedTypeSymbol> types)
    {
        return types
            .Where(LayeredTypes.IsHierarchyRoot)
            .Where(IsUsableRoot)
            .ToImmutableArray();
    }

    private bool IsUsableRoot(INamedTypeSymbol type)
    {
        string? problem = null;
        if (!type.IsAbstract)
        {
            problem = "[OpenHierarchy] is for interfaces and abstract classes";
        }
        else if (type.IsGenericType)
        {
            problem = "an open hierarchy can't be generic";
        }
        else if (!compilation.IsAccessible(type))
        {
            problem = "generated code can't access it";
        }

        if (problem is null)
        {
            return true;
        }

        diagnostics.Report(
            descriptor: Diagnostics.UnsupportedType,
            symbol: type,
            arguments: problem);
        return false;
    }

    private bool IsUsable(INamedTypeSymbol type, INamedTypeSymbol root)
    {
        string? problem = null;
        if (type.TypeKind == TypeKind.Struct)
        {
            problem = "it has to be a class";
        }
        else if (type.IsGenericType || type.ContainingType is { IsGenericType: true })
        {
            problem = "it is generic";
        }
        else if (!compilation.IsAccessible(type))
        {
            problem = "generated code can't access it";
        }

        if (problem is null)
        {
            return true;
        }

        diagnostics.Report(
            descriptor: Diagnostics.HierarchyMember,
            symbol: type,
            arguments: [root.Name, problem]);
        return false;
    }
}
