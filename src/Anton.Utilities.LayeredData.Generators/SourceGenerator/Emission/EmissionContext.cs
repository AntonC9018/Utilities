using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>What the emitters of one project share.</summary>
internal sealed class EmissionContext(ModuleModel module)
{
    public const string Runtime = "global::" + LayeredDataNames.Namespace;

    // The format escapes parts that are keywords.
    private static readonly SymbolDisplayFormat NamespaceFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted);

    public ModuleModel Module { get; } = module;
    public Naming Naming { get; } = new();

    public ObjectWriter Objects { get; } = new(
        compilation: module.Compilation,
        generatedNamespace: module.Namespace);

    public string OperationsName(ITypeSymbol type)
    {
        string name = Naming.Of(type);
        return $"{name}Operations";
    }

    public string KeyComparerName(ITypeSymbol type)
    {
        string name = Naming.Of(type);
        return $"{name}KeyComparer";
    }

    public string MapperName(ITypeSymbol type)
    {
        string name = Naming.Of(type);
        return $"{name}Mapper";
    }

    public string GlobalName(string name) => $"global::{Module.Namespace}.{name}";

    /// <summary>Finds a service of the type, in a class with the field <c>_services</c>.</summary>
    public string Service(string kind, ITypeSymbol type)
    {
        string arguments = type.FullName();
        if (kind == "Mapper")
        {
            arguments += $", {Module.LayeredTypes.BuiltNameOf(type)}";
        }

        string method = Module.LayeredTypes.RegistrationMethodOf(type);
        return $"{Runtime}.LayeredServices.{kind}<{arguments}>(_services, \"{method}\")";
    }

    /// <summary>Starts a file that only holds classes of the generated namespace.</summary>
    public IndentedTextWriter StartFile()
    {
        var ret = new IndentedTextWriter();
        ret.WriteFileStart(nullableEnable: true);
        ret.WriteLine($"namespace {Module.Namespace};");
        return ret;
    }

    /// <summary>Writes a partial declaration next to, or of, an existing type.</summary>
    public static string PartialFile(
        INamedTypeSymbol type,
        string header,
        Action<IndentedTextWriter> writeBody)
    {
        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        var path = TypeDeclarationPath.FromExisting(type);
        var headers = new List<string>();
        if (!type.ContainingNamespace.IsGlobalNamespace)
        {
            string name = type.ContainingNamespace.ToDisplayString(NamespaceFormat);
            headers.Add($"namespace {name}");
        }

        foreach (var outer in path.ContainingTypes)
        {
            using var outerWriter = new IndentedTextWriter();
            outer.WriteAsPartialDeclaration(outerWriter);
            headers.Add(outerWriter.ToString());
        }
        headers.Add(header);

        foreach (string current in headers)
        {
            writer.WriteLine(current, isMultiline: true);
            writer.WriteLine("{");
            writer.IncreaseIndent();
        }

        writeBody(writer);

        foreach (string _ in headers)
        {
            writer.DecreaseIndent();
            writer.WriteLine("}");
        }
        return writer.ToString();
    }

    /// <summary>The declaration of an existing type, without its name.</summary>
    public static string Keyword(INamedTypeSymbol type) => type.IsRecord ? "partial record" : "partial class";
}
