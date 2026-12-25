using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the method that adds the project to a service collection.</summary>
internal static class RegistrationEmitter
{
    private const string Extensions = "global::Microsoft.Extensions.DependencyInjection";
    private const string Services = $"{Extensions}.IServiceCollection";

    public static string Emit(EmissionContext context)
    {
        var module = context.Module;
        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        writer.WriteLine("namespace Microsoft.Extensions.DependencyInjection;");
        writer.WriteLine();

        // Two assemblies can have the same method, and then only the class tells them apart.
        string className = Symbols.ToIdentifier(module.Compilation.AssemblyName!)
            .Replace(oldValue: "_", newValue: "");
        writer.WriteLine($"public static class {className}LayeredDataExtensions");
        using (writer.WriteBlock())
        {
            writer.WriteLine("/// <summary>");
            writer.WriteLine($"/// Registers the layered data of <c>{module.Compilation.AssemblyName}</c>. Projects it references");
            writer.WriteLine("/// have methods of their own.");
            writer.WriteLine("/// </summary>");
            writer.WriteLine($"public static {Services} {module.Name.RegistrationMethod}(this {Services} services)");
            using (writer.WriteBlock())
            {
                WriteBody(writer: writer, context: context);
            }
        }
        return writer.ToString();
    }

    private static void WriteBody(IndentedTextWriter writer, EmissionContext context)
    {
        // The class is registered only to see later that the method has run.
        string module = context.GlobalName(LayeredDataEmitter.ModuleClass);
        writer.WriteLine("foreach (var service in services)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"if (service.ServiceType == typeof({module}))");
            using (writer.WriteBlock())
            {
                writer.WriteLine("return services;");
            }
        }

        const string add = $"{Extensions}.ServiceCollectionServiceExtensions.AddSingleton";
        writer.WriteLine();
        writer.WriteLine($"{add}<{module}>(services);");
        writer.WriteLine($"foreach (var config in {module}.Configs)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"{add}(services, config);");
        }
        if (context.Module.Features.HasScopedConfigs)
        {
            writer.WriteLine($"{EmissionContext.ScopedConfigs}.ScopedConfigsServiceCollectionExtensions.AddScopedConfigs(services);");
        }
        if (context.Module.Features.HasLayersJson)
        {
            writer.WriteLine($"{EmissionContext.LayersJson}.LayeredJsonServiceCollectionExtensions.AddLayeredJson(services, {module}.Json);");
        }
        writer.WriteLine("return services;");
    }
}
