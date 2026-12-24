using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

/// <summary>Finds what tells the items of a type apart.</summary>
internal sealed class KeyAnalyzer(Compilation compilation, DiagnosticBag diagnostics)
{
    private readonly Dictionary<INamedTypeSymbol, KeyModel?> _keys = new(SymbolEqualityComparer.Default);

    public KeyModel? Find(INamedTypeSymbol type)
    {
        if (!_keys.TryGetValue(key: type, value: out var ret))
        {
            ret = Analyze(type);
            _keys.Add(key: type, value: ret);
        }
        return ret;
    }

    private KeyModel? Analyze(INamedTypeSymbol type)
    {
        var ownMembers = KeyMembers(type.SelfAndBases());
        if (type.TypeKind == TypeKind.Interface)
        {
            ownMembers = KeyMembers(type.AllInterfaces.Insert(index: 0, item: type));
        }

        // The key of a hierarchy decides alone, so that all its types compare the same way.
        foreach (var root in LayeredTypes.HierarchyRootsOf(type))
        {
            if (Find(root) is not { } rootKey)
            {
                continue;
            }

            bool addsKey = ownMembers.Any(x => x.ContainingType.Is(type));
            if (addsKey && !LayeredTypes.IsHierarchyRoot(type))
            {
                diagnostics.Report(
                    descriptor: Diagnostics.DuplicateRole,
                    symbol: type,
                    arguments: $"[Key]: '{root.Name}' already has one");
            }
            return rootKey with
            {
                Type = type,
            };
        }

        var parts = Parts(type: type, members: ownMembers);
        if (parts.IsEmpty)
        {
            return null;
        }
        return new(Type: type, Parts: parts);
    }

    private static ImmutableArray<ISymbol> KeyMembers(IEnumerable<INamedTypeSymbol> types)
    {
        var ret = ImmutableArray.CreateBuilder<ISymbol>();
        var names = new HashSet<string>();
        foreach (var type in types)
        {
            foreach (var member in type.GetMembers())
            {
                if (member.HasAttribute(LayeredDataNames.Key) && names.Add(member.Name))
                {
                    ret.Add(member);
                }
            }
        }
        return ret.ToImmutable();
    }

    private ImmutableArray<KeyPart> Parts(INamedTypeSymbol type, ImmutableArray<ISymbol> members)
    {
        var parts = ImmutableArray.CreateBuilder<KeyPart>();
        foreach (var member in members)
        {
            if (Part(type: type, member: member) is not { } part)
            {
                continue;
            }

            if (Collections.Find(part.Type) is not null)
            {
                diagnostics.Report(
                    descriptor: Diagnostics.UnsupportedType,
                    symbol: type,
                    arguments: $"its key '{member.Name}' is a collection, and two of them are never equal");
            }
            else if (ComparesByReference(part.Type))
            {
                diagnostics.Report(
                    descriptor: Diagnostics.UnsupportedType,
                    symbol: type,
                    arguments: $"its key '{member.Name}' is a class whose objects only equal themselves; make '{part.Type.Name}' a record");
            }
            parts.Add(part);
        }

        bool hasMethod = members.Any(x => x is IMethodSymbol);
        if (hasMethod && parts.Count > 1)
        {
            diagnostics.Report(
                descriptor: Diagnostics.DuplicateRole,
                symbol: type,
                arguments: "[Key]: a method with [Key] has to be the only one");
        }
        return parts.ToImmutable();
    }

    private static bool ComparesByReference(ITypeSymbol type)
    {
        // What derives from an abstract class can still say how it compares.
        bool isPlainClass = type is INamedTypeSymbol
        {
            TypeKind: TypeKind.Class,
            IsRecord: false,
            IsAbstract: false,
            SpecialType: SpecialType.None,
        };
        if (!isPlainClass)
        {
            return false;
        }

        bool overridesEquals = ((INamedTypeSymbol) type)
            .SelfAndBases()
            .Where(x => x.SpecialType != SpecialType.System_Object)
            .SelectMany(x => x.GetMembers(nameof(Equals)))
            .Any(x => x.IsOverride);
        if (overridesEquals)
        {
            return false;
        }
        return true;
    }

    private KeyPart? Part(INamedTypeSymbol type, ISymbol member)
    {
        if (!compilation.IsAccessible(member))
        {
            diagnostics.Report(descriptor: Diagnostics.RoleNotAccessible, symbol: member);
            return null;
        }

        string owner = member.ContainingType.FullName();
        if (member is IPropertySymbol { IsStatic: false, GetMethod: not null } property)
        {
            string expression = $"(({owner}) x).{member.EscapedName()}";
            return new(Type: property.Type, Expression: expression);
        }

        if (member is IMethodSymbol { ReturnsVoid: false, IsGenericMethod: false } method)
        {
            if (method is { IsStatic: false, Parameters.Length: 0 })
            {
                string expression = $"(({owner}) x).{member.EscapedName()}()";
                return new(Type: method.ReturnType, Expression: expression);
            }

            bool takesItem = method is { IsStatic: true, Parameters.Length: 1 }
                && compilation.HasImplicitConversion(fromType: type, toType: method.Parameters[0].Type);
            if (takesItem)
            {
                string expression = $"{owner}.{member.EscapedName()}(x)";
                return new(Type: method.ReturnType, Expression: expression);
            }
        }

        diagnostics.Report(
            descriptor: Diagnostics.RoleSignature,
            symbol: member,
            arguments: $"an instance property, 'TKey {member.Name}()' or 'static TKey {member.Name}({type.Name} item)'");
        return null;
    }
}
