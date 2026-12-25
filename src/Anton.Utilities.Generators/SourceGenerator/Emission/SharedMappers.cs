using System.Collections.Immutable;
using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// Other projects can't create every handwritten mapper that this one can. This writes public
/// classes that call those.
/// </summary>
internal sealed class SharedMappers(ModuleModel module)
{
    private const string ClassName = "SharedMappers";
    private readonly Naming _naming = new();

    /// <summary>The class that other projects use for the mapper.</summary>
    public string ClassFor(HandwrittenModel mapper)
    {
        if (!NeedsWrapper(mapper))
        {
            return mapper.Implementation.RuntimeName();
        }

        string name = _naming.Of(mapper.Implementation);
        return $"global::{module.Namespace}.{ClassName}.{name}";
    }

    /// <summary>Returns null when other projects can use all the mappers.</summary>
    public string? Emit(EmissionContext context)
    {
        var wrapped = module.Handwritten
            .Where(NeedsWrapper)
            .GroupBy(x => x.Implementation, SymbolEqualityComparer.Default)
            .ToArray();
        if (wrapped.Length == 0)
        {
            return null;
        }

        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine("/// <summary>Mappers of this project, for the generated code of other projects.</summary>");
        writer.WriteLine("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
        writer.WriteLine($"public static class {ClassName}");
        using (writer.WriteBlock())
        {
            foreach (var mappers in wrapped)
            {
                WriteClass(context: context, writer: writer, mappers: mappers.ToArray());
            }
        }
        return writer.ToString();
    }

    /// <param name="mappers">What one class implements.</param>
    private void WriteClass(
        EmissionContext context,
        IndentedTextWriter writer,
        IReadOnlyList<HandwrittenModel> mappers)
    {
        var implementation = mappers[0].Implementation;
        string name = _naming.Of(implementation);
        string services = string.Join(separator: ", ", mappers.Select(x => x.Service.FullName()));
        writer.WriteLine($"public sealed class {name} : {services}");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"public static {name} Instance {{ get; }} = new();");
            foreach (var mapper in mappers)
            {
                string service = mapper.Service.FullName();
                string source = mapper.Service.TypeArguments[0].FullName();
                string built = mapper.Service.TypeArguments[1].FullName();
                string instance = context.Handwritten.Instance(implementation: implementation, service: service);
                writer.WriteLine($"{built} {service}.Map({source} from) => {instance}.Map(from);");
            }
        }
    }

    private static bool NeedsWrapper(HandwrittenModel mapper)
    {
        bool isMapper = mapper.Service.OriginalDefinition.HasMetadataName(RuntimeNames.DataMapper);
        if (!isMapper || !mapper.Service.TypeArguments.All(x => x.IsVisibleOutside()))
        {
            return false;
        }

        bool canCreate = mapper.Implementation.IsVisibleOutside() && mapper.Implementation.HasPublicInstance();
        if (canCreate)
        {
            return false;
        }
        return true;
    }
}
