using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the members that let <c>DataProvider</c> read a class.</summary>
internal static class ConfigEmitter
{
    public static string Emit(EmissionContext context, ConfigModel config)
    {
        string type = config.Type.FullName();
        string nodeData = $"{EmissionContext.Layers}.INodeData<{type}>";
        string keyType = $"{EmissionContext.Layers}.NodeDataKey<{type}>";
        bool isRead = context.Module.Features.HasScopedConfigs;
        string interfaces = isRead ? $"{nodeData}, {ReadInterface(type)}" : nodeData;
        string header = $"{EmissionContext.Keyword(config.Type)} {config.Type.EscapedName()} : {interfaces}";
        string keyLiteral = SymbolDisplay.FormatLiteral(value: config.Key, quote: true);
        string keyValue = $"new {keyType}(new {EmissionContext.Layers}.NodeDataKey({keyLiteral}))";
        var bases = config.Type
            .SelfAndBases()
            .Skip(1)
            .ToArray();
        // A member can't have the name of its class either.
        bool hasOwnKey = config.Type.Name == "Key" || config.Type.GetMembers("Key").Any();
        var inherited = bases
            .SelectMany(x => x.GetMembers("Key"))
            .ToArray();
        bool inheritsOther = inherited.Any(x => !IsNodeDataKey(x));

        // What this generator adds to a base class of the same project isn't visible to it.
        bool hidesKey = inherited.Length > 0 || bases.Any(x => x.HasAttribute(RuntimeNames.LayeredData));
        string modifiers = hidesKey ? "public static new" : "public static";
        return EmissionContext.PartialFile(type: config.Type, header: header, writeBody: writer =>
        {
            if (hasOwnKey || inheritsOther)
            {
                writer.WriteLine($"static {keyType} {nodeData}.Key => {keyValue};");
            }
            else
            {
                writer.WriteLine("/// <summary>Finds the config in the nodes of the tree.</summary>");
                writer.WriteLine($"{modifiers} {keyType} Key {{ get; }} = {keyValue};");
            }
            writer.WriteLine();
            writer.WriteLine($"static {EmissionContext.Operations}.IObjectOperations<{type}> {nodeData}.Operations => {context.OperationsInstance(config.Type)};");
            if (isRead)
            {
                writer.WriteLine();
                writer.WriteLine($"static {type}? {ReadInterface(type)}.Read({EmissionContext.ScopedConfigs}.DataProvider provider) => provider.GetConfig<{type}>();");
            }
        });
    }

    private static bool IsNodeDataKey(ISymbol member)
    {
        return member is IPropertySymbol { IsStatic: true, Type: INamedTypeSymbol type }
            && type.OriginalDefinition.HasMetadataName(RuntimeNames.NodeDataKey);
    }

    /// <summary>Lets a handwritten built class be read, although it only has its own members.</summary>
    public static string EmitHandwrittenBuilt(
        EmissionContext context,
        INamedTypeSymbol config,
        HandwrittenBuiltModel model)
    {
        var built = model.Type;
        string builtName = built.FullName();
        string configName = config.FullName();
        string service = $"{EmissionContext.Building}.IDataMapper<{configName}, {builtName}>";
        string mapper = context.Handwritten.Instance(implementation: model.Mapper, service: service);
        string header = $"{EmissionContext.Keyword(built)} {built.EscapedName()} : {ReadInterface(builtName)}";
        return EmissionContext.PartialFile(type: built, header: header, writeBody: writer =>
        {
            WriteBuiltRead(
                writer: writer,
                config: config,
                built: builtName,
                mapper: mapper);
        });
    }

    public static string ReadInterface(string type) => $"{EmissionContext.ScopedConfigs}.ILayeredData<{type}>";

    public static void WriteBuiltRead(
        IndentedTextWriter writer,
        INamedTypeSymbol config,
        string built,
        string mapper)
    {
        writer.WriteLine($"static {built}? {ReadInterface(built)}.Read({EmissionContext.ScopedConfigs}.DataProvider provider)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"return provider.Get<{config.FullName()}>() is {{ }} config ? {mapper}.Map(config) : null;");
        }
    }
}
