using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>
/// Creates and changes objects from the outside. Members that C# doesn't allow it for, like
/// <c>init</c> setters, are reached through accessors that the runtime links without reflection.
/// </summary>
internal sealed class ObjectWriter(Compilation compilation, string generatedNamespace)
{
    private const string ClassName = "Accessors";
    private readonly Naming _naming = new();
    private readonly Dictionary<ISymbol, string> _names = new(SymbolEqualityComparer.Default);
    private readonly List<string> _declarations = [];

    public string Create(IMethodSymbol constructor, IEnumerable<string> arguments)
    {
        string joined = string.Join(separator: ", ", arguments);
        if (!compilation.IsAccessible(constructor))
        {
            return $"{Accessor(constructor)}({joined})";
        }

        string ret = $"new {constructor.ContainingType.FullName()}({joined})";
        if (constructor.HasAttribute("System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))
        {
            return ret;
        }

        var required = RequiredMembers(constructor.ContainingType)
            .Select(x => $"{x} = default!")
            .ToArray();
        if (required.Length == 0)
        {
            return ret;
        }
        return $"{ret} {{ {string.Join(separator: ", ", required)} }}";
    }

    /// <param name="target">An expression, which has to be a variable for a struct.</param>
    public string Assign(
        string target,
        IPropertySymbol property,
        string value)
    {
        if (compilation.IsSettable(property))
        {
            return $"{target}.{property.EscapedName()} = {value};";
        }

        string reference = property.ContainingType.IsValueType ? "ref " : "";
        return $"{Accessor(property.SetMethod!)}({reference}{target}, {value});";
    }

    /// <summary>Returns null when nothing needed an accessor.</summary>
    public string? Emit()
    {
        if (_declarations.Count == 0)
        {
            return null;
        }

        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        writer.WriteLine($"namespace {generatedNamespace};");
        writer.WriteLine();
        writer.WriteLine($"internal static class {ClassName}");
        using (writer.WriteBlock())
        {
            foreach (string declaration in _declarations)
            {
                writer.WriteLine(declaration, isMultiline: true);
            }
        }
        return writer.ToString();
    }

    private static IEnumerable<string> RequiredMembers(INamedTypeSymbol type)
    {
        return type
            .SelfAndBases()
            .SelectMany(x => x.GetMembers())
            .Where(x => x is IPropertySymbol { IsRequired: true, IsOverride: false } or IFieldSymbol { IsRequired: true })
            .Select(x => x.EscapedName());
    }

    private string Accessor(IMethodSymbol method)
    {
        if (!_names.TryGetValue(key: method, value: out string? name))
        {
            name = Declare(method);
            _names.Add(key: method, value: name);
        }
        return $"global::{generatedNamespace}.{ClassName}.{name}";
    }

    private string Declare(IMethodSymbol method)
    {
        var type = method.ContainingType;
        string typeName = type.FullName();
        var parameters = method.Parameters
            .Select((x, i) => $"{x.Type.DeclaredName()} value{i}")
            .ToList();
        if (method.MethodKind == MethodKind.Constructor)
        {
            string constructorName = _naming.Unique($"New{type.Name}");
            string constructorDeclaration = Declaration(
                kind: "UnsafeAccessorKind.Constructor",
                returnType: typeName,
                name: constructorName,
                parameters: parameters);
            _declarations.Add(constructorDeclaration);
            return constructorName;
        }

        string reference = type.IsValueType ? "ref " : "";
        parameters.Insert(index: 0, item: $"{reference}{typeName} target");
        string ret = _naming.Unique($"{type.Name}_{method.Name}");
        string declaration = Declaration(
            kind: $"UnsafeAccessorKind.Method, Name = \"{method.MetadataName}\"",
            returnType: "void",
            name: ret,
            parameters: parameters);
        _declarations.Add(declaration);
        return ret;
    }

    private static string Declaration(
        string kind,
        string returnType,
        string name,
        IEnumerable<string> parameters)
    {
        const string prefix = "global::System.Runtime.CompilerServices";
        return $"""
            [{prefix}.UnsafeAccessor({prefix}.{kind})]
            public static extern {returnType} {name}({string.Join(separator: ", ", parameters)});
            """;
    }
}
