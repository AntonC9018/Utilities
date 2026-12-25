using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the attributes that tell the generator in other projects what this one has.</summary>
internal static class GeneratedClassesEmitter
{
    /// <summary>Returns null when there is nothing to tell.</summary>
    public static string? Emit(EmissionContext context)
    {
        var attributes = Operations(context)
            .Concat(Mappers(context))
            .ToArray();
        if (attributes.Length == 0)
        {
            return null;
        }

        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        foreach (string attribute in attributes)
        {
            writer.WriteLine($"[assembly: {attribute}]");
        }
        return writer.ToString();
    }

    private static IEnumerable<string> Operations(EmissionContext context)
    {
        return context.Module.Operations
            .Where(x => context.Module.LayeredTypes.IsOwn(x.Type))
            .Select(x =>
            {
                string name = context.OperationsClass(x.Type)!;
                string key = context.HasKey(x.Type) ? ", HasKey = true" : "";
                return $"global::{RuntimeNames.GeneratedOperations}(typeof({x.Type.RuntimeName()}), typeof({name}){key})";
            });
    }

    private static IEnumerable<string> Mappers(EmissionContext context)
    {
        var generated = context.Module.Built.Select(x => Mapper(
            source: x.Source.Type.RuntimeName(),
            built: x.FullName,
            mapper: context.ClassNames.FullName(type: x.Source.Type, suffix: GeneratedNames.MapperSuffix)));
        var handwritten = context.Module.Handwritten
            .Where(x => x.Service.OriginalDefinition.HasMetadataName(RuntimeNames.DataMapper))
            .Where(x => context.Module.LayeredTypes.IsOwn(x.Service.TypeArguments[0]))
            .Select(x => Mapper(
                source: x.Service.TypeArguments[0].RuntimeName(),
                built: x.Service.TypeArguments[1].RuntimeName(),
                mapper: context.SharedMappers.ClassFor(x)));
        return generated.Concat(handwritten);
    }

    private static string Mapper(
        string source,
        string built,
        string mapper)
    {
        return $"global::{RuntimeNames.GeneratedMapper}(typeof({source}), typeof({built}), typeof({mapper}))";
    }
}
