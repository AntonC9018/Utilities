using System.Collections.Immutable;
using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes all files of one project.</summary>
internal sealed class ModuleEmitter(ModuleModel module)
{
    private readonly ImmutableArray<GeneratedFile>.Builder _files = ImmutableArray.CreateBuilder<GeneratedFile>();
    private readonly EmissionContext _context = new(module);

    public ImmutableArray<GeneratedFile> Emit()
    {
        foreach (var config in module.Configs)
        {
            string text = ConfigEmitter.Emit(context: _context, config: config);
            Add(name: FileName(type: config.Type, suffix: ".Config"), text: text);
        }

        EmitBuilt();

        var operations = new OperationsEmitter(_context);
        foreach (var type in module.Types.Where(x => !x.IsHandwritten))
        {
            string text = operations.Emit(type);
            Add(name: FileName(type: type.Type, suffix: ".Operations"), text: text);
        }

        foreach (var key in module.Keys)
        {
            string text = KeyComparerEmitter.Emit(context: _context, key: key);
            Add(name: FileName(type: key.Type, suffix: ".KeyComparer"), text: text);
        }

        var json = new JsonEmitter(_context);
        Add(name: "Json", text: json.Emit());
        Add(name: "Registration", text: RegistrationEmitter.Emit(_context));

        // Every file before can need an accessor.
        if (_context.Objects.Emit() is { } accessors)
        {
            Add(name: "Accessors", text: accessors);
        }
        return _files.ToImmutable();
    }

    private void EmitBuilt()
    {
        var emitter = new BuiltEmitter(_context);
        foreach (var built in module.Built)
        {
            var type = built.Source.Type;
            string classText = emitter.EmitClass(built);
            string mapperText = emitter.EmitMapper(built);
            Add(name: FileName(type: type, suffix: ".Built"), text: classText);
            Add(name: FileName(type: type, suffix: ".Mapper"), text: mapperText);
        }

        var handwritten = module.Configs
            .SelectMany(x => x.HandwrittenBuilt)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Where(x => !IsLayeredData(x));
        foreach (var built in handwritten)
        {
            string text = ConfigEmitter.EmitHandwrittenBuilt(context: _context, built: built);
            Add(name: FileName(type: built, suffix: ".LayeredData"), text: text);
        }
    }

    private static bool IsLayeredData(INamedTypeSymbol type)
    {
        return type.AllInterfaces.Any(x => x.HasMetadataName(LayeredDataNames.LayeredDataInterface));
    }

    private string FileName(INamedTypeSymbol type, string suffix) => $"{_context.Naming.Of(type)}{suffix}";

    private void Add(string name, string text)
    {
        var file = new GeneratedFile(Name: $"{name}.g.cs", Text: text);
        _files.Add(file);
    }
}
