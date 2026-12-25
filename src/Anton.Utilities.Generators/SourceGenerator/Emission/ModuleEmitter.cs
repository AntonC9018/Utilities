using System.Collections.Immutable;
using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes all files of one project.</summary>
internal sealed class ModuleEmitter(ModuleModel module, CancellationToken cancellationToken)
{
    private readonly ImmutableArray<GeneratedFile>.Builder _files = ImmutableArray.CreateBuilder<GeneratedFile>();
    private readonly EmissionContext _context = new(module);

    public ImmutableArray<GeneratedFile> Emit()
    {
        foreach (var config in module.Configs)
        {
            string text = ConfigEmitter.Emit(context: _context, config: config);
            Add(type: config.Type, suffix: ".Config", text: text);
        }

        EmitBuilt();
        EmitOperations();
        if (module.Features.HasLayers)
        {
            EmitLayers();
        }

        Add(name: "SharedMappers", text: _context.SharedMappers.Emit(_context));

        // Every file before can need something from these.
        Add(name: "Handwritten", text: _context.Handwritten.Emit(_context));
        Add(name: "Accessors", text: _context.Objects.Emit());
        Add(name: "GeneratedClasses", text: GeneratedClassesEmitter.Emit(_context));
        return _files.ToImmutable();
    }

    private void EmitOperations()
    {
        var operations = new OperationsEmitter(_context);
        var properties = new PropertiesEmitter(_context);
        var editors = new EditorEmitter(_context);
        foreach (var model in module.Operations)
        {
            Add(type: model.Type, suffix: ".Operations", text: operations.Emit(model));
            if (model.Layered is not { } layered)
            {
                continue;
            }

            Add(type: model.Type, suffix: ".Properties", text: properties.Emit(layered));
            Add(type: model.Type, suffix: ".Editor", text: editors.Emit(layered));
        }
        Add(name: "HierarchyMembers", text: HierarchyEmitter.Emit(_context));
    }

    private void EmitLayers()
    {
        if (module.Configs.IsEmpty && module.HierarchyMembers.IsEmpty)
        {
            return;
        }

        if (module.Features.HasLayersJson)
        {
            var json = new JsonEmitter(_context);
            Add(name: "Json", text: json.Emit());
        }

        Add(name: "LayeredData", text: LayeredDataEmitter.Emit(_context));
        if (module.Features.HasRegistration)
        {
            Add(name: "Registration", text: RegistrationEmitter.Emit(_context));
        }
    }

    private void EmitBuilt()
    {
        var emitter = new BuiltEmitter(_context);
        foreach (var built in module.Built)
        {
            var type = built.Source.Type;
            Add(type: type, suffix: ".Built", text: emitter.EmitClass(built));
            Add(type: type, suffix: ".Mapper", text: emitter.EmitMapper(built));
        }

        foreach (var config in module.Configs)
        {
            foreach (var built in config.HandwrittenBuilt.Where(x => !IsLayeredData(x.Type)))
            {
                string text = ConfigEmitter.EmitHandwrittenBuilt(
                    context: _context,
                    config: config.Type,
                    model: built);
                Add(type: built.Type, suffix: ".LayeredData", text: text);
            }
        }
    }

    private static bool IsLayeredData(INamedTypeSymbol type)
    {
        return type.AllInterfaces.Any(x => x.OriginalDefinition.HasMetadataName(RuntimeNames.LayeredDataInterface));
    }

    private void Add(
        ITypeSymbol type,
        string suffix,
        string text)
    {
        Add(name: $"{_context.FileNames.Of(type)}{suffix}", text: text);
    }

    private void Add(string name, string? text)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (text is null)
        {
            return;
        }

        var file = new GeneratedFile(Name: $"{name}.g.cs", Text: text);
        _files.Add(file);
    }
}
