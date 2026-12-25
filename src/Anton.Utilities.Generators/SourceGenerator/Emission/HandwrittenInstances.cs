using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <param name="Name">What the generated class with the object is called.</param>
/// <param name="Type">The class of the object.</param>
internal readonly record struct HandwrittenInstance(string Name, INamedTypeSymbol Type);

/// <summary>Gives generated code the objects of handwritten classes, one for each class.</summary>
internal sealed class HandwrittenInstances
{
    private const string ClassName = "Handwritten";

    private readonly ModuleModel _module;
    private readonly Naming _naming = new();
    private readonly List<HandwrittenInstance> _created = [];
    private readonly HashSet<INamedTypeSymbol> _seen = new(SymbolEqualityComparer.Default);

    public HandwrittenInstances(ModuleModel module)
    {
        _module = module;

        // A class can't have a member with its own name.
        _ = _naming.Unique(ClassName);
        _ = _naming.Unique("Instance");
    }

    /// <param name="service">The interface to use it as, because the class can implement it explicitly.</param>
    public string Instance(INamedTypeSymbol implementation, string service)
    {
        return $"(({service}) {Instance(implementation)})";
    }

    private string Instance(INamedTypeSymbol implementation)
    {
        if (implementation.InstanceMember(_module.Compilation) is not null)
        {
            return $"{implementation.FullName()}.Instance";
        }

        string name = _naming.Of(implementation);
        if (_seen.Add(implementation))
        {
            _created.Add(new(Name: name, Type: implementation));
        }
        return $"global::{_module.Namespace}.{ClassName}.{name}.Instance";
    }

    /// <summary>Returns null when nothing needed an object.</summary>
    public string? Emit(EmissionContext context)
    {
        if (_created.Count == 0)
        {
            return null;
        }

        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine("/// <summary>The objects are apart, so that creating one of them doesn't need the others.</summary>");
        writer.WriteLine($"internal static class {ClassName}");
        using (writer.WriteBlock())
        {
            foreach (var (name, type) in _created)
            {
                writer.WriteLine($"internal static class {name}");
                using (writer.WriteBlock())
                {
                    writer.WriteLine($"public static readonly {type.FullName()} Instance = new();");
                }
            }
        }
        return writer.ToString();
    }
}
