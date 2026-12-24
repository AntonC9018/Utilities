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
        bool hasOwnKey = config.Type
            .SelfAndBases()
            .Any(x => x.GetMembers("Key").Any());
        return EmissionContext.PartialFile(type: config.Type, header: header, writeBody: writer =>
        {
            if (hasOwnKey)
            {
                writer.WriteLine($"static {keyType} {nodeData}.Key => {keyValue};");
            }
            else
            {
                writer.WriteLine("/// <summary>Finds the config in the nodes of the tree.</summary>");
                writer.WriteLine($"public static {keyType} Key {{ get; }} = {keyValue};");
            }
            writer.WriteLine();
            writer.WriteLine(RegistrationMethod(context));
        });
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
