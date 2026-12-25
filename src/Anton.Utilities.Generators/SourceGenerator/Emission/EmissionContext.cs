using System.Collections.Immutable;
using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.Generators.Emission;

/// <summary>What the emitters of one project share.</summary>
internal sealed class EmissionContext(ModuleModel module)
{
    public const string Operations = "global::" + RuntimeNames.OperationsNamespace;
    public const string Building = "global::" + RuntimeNames.BuildingNamespace;
    public const string Layers = "global::" + RuntimeNames.LayersNamespace;
    public const string ScopedConfigs = "global::" + RuntimeNames.ScopedConfigsNamespace;
    public const string LayersJson = "global::" + RuntimeNames.LayersJsonNamespace;

    // The format escapes parts that are keywords.
    private static readonly SymbolDisplayFormat NamespaceFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted);

    private readonly Dictionary<ITypeSymbol, OperationsModel> _operations = ByType(module.Operations);

    private readonly Dictionary<INamedTypeSymbol, PropertiesClass> _propertiesClasses = new(SymbolEqualityComparer.Default);

    public ModuleModel Module { get; } = module;
    public Naming FileNames { get; } = new();
    public ClassNames ClassNames { get; } = new(module);
    public HandwrittenInstances Handwritten { get; } = new(module);
    public SharedMappers SharedMappers { get; } = new(module);

    public RecursiveTypes RecursiveTypes { get; } = new(module);

    public ObjectWriter Objects { get; } = new(
        compilation: module.Compilation,
        generatedNamespace: module.Namespace);

    public string GlobalName(string name) => $"global::{Module.Namespace}.{name}";

    /// <summary>
    /// The class with the operations of a type, from this project or the one that declares the
    /// type. Null when nothing needed one so far.
    /// </summary>
    public string? OperationsClass(ITypeSymbol type)
    {
        if (_operations.ContainsKey(type))
        {
            return ClassNames.FullName(type: type, suffix: GeneratedNames.OperationsSuffix);
        }

        if (Module.LayeredTypes.Referenced(type) is { } referenced)
        {
            return referenced.Class.FullName();
        }
        return null;
    }

    /// <summary>Whether something says what the key of the type is.</summary>
    public bool HasKey(ITypeSymbol type)
    {
        if (_operations.TryGetValue(key: type, value: out var model) && model.Key is not null)
        {
            return true;
        }

        bool isRegistered = Module.LayeredTypes.HasRegisteredKey(type);
        return isRegistered;
    }

    private static Dictionary<ITypeSymbol, OperationsModel> ByType(ImmutableArray<OperationsModel> operations)
    {
        var ret = new Dictionary<ITypeSymbol, OperationsModel>(SymbolEqualityComparer.Default);
        foreach (var model in operations)
        {
            ret.Add(key: model.Type, value: model);
        }
        return ret;
    }

    /// <summary>The one object with the operations of a type that has them.</summary>
    public string OperationsInstance(ITypeSymbol type)
    {
        string name = OperationsClass(type) ?? throw new UnexpectedModelException(type);
        return $"{name}.Instance";
    }

    /// <summary>The operations of a list whose items merge by their keys.</summary>
    public string KeyedListInstance(ITypeSymbol item)
    {
        string name = OperationsClass(item) ?? throw new UnexpectedModelException(item);
        return $"{name}.List";
    }

    /// <summary>The object that creates the built form of a type. Null when it appears unchanged.</summary>
    public string? MapperInstance(ITypeSymbol type)
    {
        if (Module.LayeredTypes.MapperOf(type) is not { } mapper)
        {
            return null;
        }

        string service = $"{Building}.IDataMapper<{type.FullName()}, {mapper.BuiltName}>";
        return MapperInstance(type: type, mapper: mapper.Mapper, service: service);
    }

    private string MapperInstance(
        ITypeSymbol type,
        INamedTypeSymbol? mapper,
        string service)
    {
        if (mapper is null)
        {
            string name = ClassNames.FullName(type: type, suffix: GeneratedNames.MapperSuffix);
            return $"{name}.Instance";
        }
        return Handwritten.Instance(implementation: mapper, service: service);
    }

    /// <summary>The members of the class with the properties of a type.</summary>
    public PropertiesClass PropertiesOf(LayeredTypeModel model)
    {
        if (!_propertiesClasses.TryGetValue(key: model.Type, value: out var ret))
        {
            ret = new(context: this, model: model);
            _propertiesClasses.Add(key: model.Type, value: ret);
        }
        return ret;
    }

    /// <summary>Starts a file that only holds classes of the generated namespace.</summary>
    public IndentedTextWriter StartFile() => StartFile(Module.Namespace);

    /// <summary>Starts a file for the classes that are generated for a type.</summary>
    public IndentedTextWriter StartFile(ITypeSymbol type) => StartFile(ClassNames.Namespace(type));

    private static IndentedTextWriter StartFile(string? namespaceName)
    {
        var ret = new IndentedTextWriter();
        ret.WriteFileStart(nullableEnable: true);
        if (namespaceName is not null)
        {
            ret.WriteLine($"namespace {namespaceName};");
        }
        return ret;
    }

    /// <summary>Returns null for the global namespace.</summary>
    public static string? DeclaredNamespace(INamespaceSymbol symbol)
    {
        if (symbol.IsGlobalNamespace)
        {
            return null;
        }
        return symbol.ToDisplayString(NamespaceFormat);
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
        if (DeclaredNamespace(type.ContainingNamespace) is { } name)
        {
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

    /// <summary>What documentation comments call a type.</summary>
    public static string Documented(ITypeSymbol type)
    {
        // A comment can only refer to a generic type without its arguments.
        if (type is not INamedTypeSymbol { IsGenericType: false })
        {
            string text = type
                .ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
                .Replace(oldValue: "<", newValue: "&lt;")
                .Replace(oldValue: ">", newValue: "&gt;");
            return $"<c>{text}</c>";
        }
        return $"<see cref=\"{type.RuntimeName()}\"/>";
    }

    /// <summary>The property in a <c>cref</c>. Its class can be generic.</summary>
    public static string DocumentedReference(IPropertySymbol property)
    {
        var original = property.OriginalDefinition;
        string type = original.ContainingType
            .RuntimeName()
            .Replace(oldChar: '<', newChar: '{')
            .Replace(oldChar: '>', newChar: '}');
        return $"{type}.{original.EscapedName()}";
    }
}
