using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the lists of what the project has, which work without a container.</summary>
internal static class LayeredDataEmitter
{
    /// <summary>The class in the generated namespace, whose name is the same in every project.</summary>
    public const string ModuleClass = "Module";

    private const string Descriptor = $"{EmissionContext.Layers}.NodeDataDescriptor";
    private const string DescriptorList = $"global::System.Collections.Generic.IReadOnlyList<{Descriptor}>";
    private const string JsonModule = $"{EmissionContext.LayersJson}.LayeredJsonModule";

    public static string Emit(EmissionContext context)
    {
        var module = context.Module;
        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        writer.WriteLine($"namespace {module.Namespace}");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"internal sealed class {ModuleClass}");
            using (writer.WriteBlock())
            {
                WriteModule(writer: writer, context: context);
            }
        }

        // Other projects can have a class with this name, so generated code doesn't use it.
        string moduleClass = context.GlobalName(ModuleClass);
        writer.WriteLine();
        writer.WriteLine($"namespace {RuntimeNames.LayersNamespace}");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"/// <summary>The layered data of <c>{module.Compilation.AssemblyName}</c>, without the projects it references.</summary>");
            writer.WriteLine($"public static class {module.Name.Class}");
            using (writer.WriteBlock())
            {
                writer.WriteLine($"public static {DescriptorList} Configs => {moduleClass}.Configs;");
                if (module.Features.HasLayersJson)
                {
                    writer.WriteLine();
                    writer.WriteLine("/// <summary>What the project adds to the serialized form of layers.</summary>");
                    writer.WriteLine($"public static {JsonModule} Json => {moduleClass}.Json;");
                }
            }
        }
        return writer.ToString();
    }

    private static void WriteModule(IndentedTextWriter writer, EmissionContext context)
    {
        var module = context.Module;
        writer.WriteLine($"public static {DescriptorList} Configs {{ get; }} = new {Descriptor}[]");
        using (writer.WriteBlock(";"))
        {
            foreach (var config in module.Configs)
            {
                writer.WriteLine($"{Descriptor}.Of<{config.Type.FullName()}>(),");
            }
        }
        if (!module.Features.HasLayersJson)
        {
            return;
        }

        const string member = $"{EmissionContext.LayersJson}.HierarchyMember";
        writer.WriteLine();
        writer.WriteLine($"public static {JsonModule} Json {{ get; }} = new(");
        writer.IncreaseIndent();
        writer.WriteLine($"resolver: new {context.GlobalName(JsonEmitter.ClassName)}(),");
        writer.WriteLine("configs: Configs,");
        writer.WriteLine($"hierarchyMembers: new {member}[]");
        using (writer.WriteBlock(");"))
        {
            foreach (var current in module.HierarchyMembers)
            {
                writer.WriteLine($"{member}.Create<{current.Root.FullName()}, {current.Type.FullName()}>(\"{current.Type.Name}\"),");
            }
        }
        writer.DecreaseIndent();
    }
}
