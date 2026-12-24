using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes the members that let <c>DataProvider</c> read a class.</summary>
internal static class ConfigEmitter
{
    public static string Emit(EmissionContext context, ConfigModel config)
    {
        string type = config.Type.FullName();
        string nodeData = $"{EmissionContext.Runtime}.INodeData<{type}>";
        string keyType = $"{EmissionContext.Runtime}.NodeDataKey<{type}>";
        string header = $"{EmissionContext.Keyword(config.Type)} {config.Type.EscapedName()} : {nodeData}";
        string keyLiteral = SymbolDisplay.FormatLiteral(value: config.Key, quote: true);
        string keyValue = $"new {keyType}(new {EmissionContext.Runtime}.NodeDataKey({keyLiteral}))";
        var bases = config.Type
            .SelfAndBases()
            .Skip(1)
            .ToArray();
        bool hasOwnKey = config.Type.GetMembers("Key").Any();
        var inherited = bases
            .SelectMany(x => x.GetMembers("Key"))
            .ToArray();
        bool inheritsOther = inherited.Any(x => !IsNodeDataKey(x));

        // What this generator adds to a base class of the same project isn't visible to it.
        bool hidesKey = inherited.Length > 0 || bases.Any(x => x.HasAttribute(LayeredDataNames.LayeredData));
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
            writer.WriteLine(RegistrationMethod(context));
        });
    }

    private static bool IsNodeDataKey(ISymbol member)
    {
        return member is IPropertySymbol { IsStatic: true, Type: INamedTypeSymbol type }
            && type.OriginalDefinition.HasMetadataName(LayeredDataNames.NodeDataKey);
    }

    /// <summary>Lets a handwritten built class be read, although it only has its own members.</summary>
    public static string EmitHandwrittenBuilt(EmissionContext context, INamedTypeSymbol built)
    {
        string header = $"{EmissionContext.Keyword(built)} {built.EscapedName()} : {EmissionContext.Runtime}.ILayeredData";
        return EmissionContext.PartialFile(type: built, header: header, writeBody: writer =>
        {
            writer.WriteLine(RegistrationMethod(context));
        });
    }

    public static string RegistrationMethod(EmissionContext context)
    {
        return $"static string {EmissionContext.Runtime}.ILayeredData.RegistrationMethod => \"{context.Module.RegistrationMethod}\";";
    }
}
