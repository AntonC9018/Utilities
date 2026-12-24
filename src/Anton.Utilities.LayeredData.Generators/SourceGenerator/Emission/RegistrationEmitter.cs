using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes the method that registers everything the project has.</summary>
internal static class RegistrationEmitter
{
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.IServiceCollection";

    public static string Emit(EmissionContext context)
    {
        var module = context.Module;
        using var writer = new IndentedTextWriter();
        writer.WriteFileStart(nullableEnable: true);
        WriteAttribute(writer: writer, module: module);
        writer.WriteLine();
        writer.WriteLine($"namespace {module.Namespace}");
        using (writer.WriteBlock())
        {
            writer.WriteLine("/// <summary>Marks the project as registered.</summary>");
            writer.WriteLine("internal sealed class Module;");
        }

        writer.WriteLine();
        writer.WriteLine("namespace Microsoft.Extensions.DependencyInjection");
        using (writer.WriteBlock())
        {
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
                writer.WriteLine($"public static {Services} {module.RegistrationMethod}(this {Services} services)");
                using (writer.WriteBlock())
                {
                    WriteBody(writer: writer, context: context);
                }
            }
        }
        return writer.ToString();
    }

    private static void WriteAttribute(IndentedTextWriter writer, ModuleModel module)
    {
        var types = module.Types
            .Select(x => x.Type)
            .Concat(module.HierarchyRoots)
            .Select(x => $", typeof({x.RuntimeName()})");
        string[] lists =
        [
            HandwrittenList(module: module, argument: "Mergers", service: LayeredDataNames.Merger),
            HandwrittenList(module: module, argument: "Operations", service: LayeredDataNames.BasicOperations),
            KeyComparers(module),
            HandwrittenList(module: module, argument: "Mapped", service: LayeredDataNames.DataMapper),
        ];
        writer.WriteLine($"[assembly: global::{LayeredDataNames.Registration}(\"{module.RegistrationMethod}\"{string.Concat(types)}{string.Concat(lists)})]");
    }

    private static string KeyComparers(ModuleModel module)
    {
        var types = module.Keys
            .Select(x => x.Type)
            .Concat(HandwrittenTypes(module: module, service: LayeredDataNames.KeyComparer));
        return TypeList(argument: "KeyComparers", types: types);
    }

    private static string HandwrittenList(
        ModuleModel module,
        string argument,
        string service)
    {
        return TypeList(argument: argument, types: HandwrittenTypes(module: module, service: service));
    }

    private static IEnumerable<ITypeSymbol> HandwrittenTypes(ModuleModel module, string service)
    {
        return module.Handwritten
            .Select(x => x.Service)
            .Where(x => x.OriginalDefinition.HasMetadataName(service))
            .SelectMany(x => x.TypeArguments);
    }

    private static string TypeList(string argument, IEnumerable<ITypeSymbol> types)
    {
        string items = string.Join(separator: ", ", types.Select(x => $"typeof({x.RuntimeName()})"));
        if (items.Length == 0)
        {
            return "";
        }
        return $", {argument} = new global::System.Type[] {{ {items} }}";
    }

    private static void WriteBody(IndentedTextWriter writer, EmissionContext context)
    {
        string moduleName = context.GlobalName("Module");
        writer.WriteLine($"if (!{EmissionContext.Runtime}.LayeredDataModule.TryBegin<{moduleName}>(services, out var module))");
        using (writer.WriteBlock())
        {
            writer.WriteLine("return services;");
        }

        writer.WriteLine();
        foreach (string call in Calls(context))
        {
            writer.WriteLine($"module.{call};");
        }
        writer.WriteLine("return services;");
    }

    /// <summary>
    /// Handwritten implementations and the keys of hierarchies come first, because the calls after
    /// them only add what is missing.
    /// </summary>
    private static IEnumerable<string> Calls(EmissionContext context)
    {
        var module = context.Module;
        var registrations = module.Handwritten
            .Select(x => $"Handwritten<{x.Service.FullName()}, {x.Implementation.FullName()}>()")
            .Concat(module.Keys.Select(x => $"KeyComparer<{x.Type.FullName()}>(new {context.GlobalName(context.KeyComparerName(x.Type))}())"))
            .Concat(module.Types
                .Where(x => !x.IsHandwritten)
                .Select(x => Operations(context: context, type: x.Type)))
            .Concat(module.ImmutableTypes.Select(x => $"Immutable<{x.FullName()}>()"))
            .Concat(module.HierarchyRoots
                .Where(x => !LayeredTypes.IsImmutable(x))
                .Select(x => $"OpenHierarchy<{x.FullName()}>()"))
            .Concat(module.HierarchyMembers.Select(x => $"OpenHierarchyMember<{x.Root.FullName()}, {x.Type.FullName()}>()"))
            .Concat(module.KeyedListItems.Select(x => KeyedList(module: module, item: x)))
            .Concat(module.Built.Select(x => Mapper(context: context, built: x)))
            .Concat(module.Configs.SelectMany(x => Config(module: module, config: x)));
        string jsonResolver = context.GlobalName(JsonEmitter.ClassName);
        return registrations.Append($"Json(new {jsonResolver}())");
    }

    private static string KeyedList(ModuleModel module, ITypeSymbol item)
    {
        string method = module.LayeredTypes.RegistrationMethodOf(item);
        return $"KeyedList<{item.FullName()}>(\"{method}\")";
    }

    private static string Operations(EmissionContext context, INamedTypeSymbol type)
    {
        string name = context.GlobalName(context.OperationsName(type));
        return $"Operations<{type.FullName()}, {name}>(static x => new(x))";
    }

    private static string Mapper(EmissionContext context, BuiltModel built)
    {
        var type = built.Source.Type;
        string name = context.GlobalName(context.MapperName(type));
        return $"Mapper<{type.FullName()}, {built.FullName}>(static x => new {name}(x))";
    }

    private static IEnumerable<string> Config(ModuleModel module, ConfigModel config)
    {
        string type = config.Type.FullName();
        yield return $"Config<{type}>()";

        foreach (var built in module.Built)
        {
            if (built.Source.Type.Is(config.Type))
            {
                yield return $"BuiltConfig<{type}, {built.FullName}>()";
            }
        }
        foreach (var built in config.HandwrittenBuilt)
        {
            yield return $"BuiltConfig<{type}, {built.FullName()}>()";
        }
    }
}
