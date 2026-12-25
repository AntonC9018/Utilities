using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// Knows which types can be inside themselves. Objects that point at each other would never end,
/// and running out of stack ends the process, so the generated code for these checks it.
/// </summary>
internal sealed class RecursiveTypes
{
    private readonly Dictionary<ISymbol, LayeredTypeModel> _models = new(SymbolEqualityComparer.Default);

    public RecursiveTypes(ModuleModel module)
    {
        foreach (var built in module.Built)
        {
            _models[built.Source.Type] = built.Source;
        }
        foreach (var operations in module.Operations)
        {
            if (operations.Layered is { } layered)
            {
                _models[layered.Type] = layered;
            }
        }
    }

    public void WriteStackCheck(IndentedTextWriter writer, INamedTypeSymbol type)
    {
        if (CanContainItself(type))
        {
            writer.WriteLine("global::System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();");
        }
    }

    private bool CanContainItself(INamedTypeSymbol type)
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            foreach (var part in PartsOf(pending.Pop()))
            {
                // Another project can add a type to the hierarchy that contains this one.
                if (part.Is(type) || LayeredTypes.IsHierarchyRoot(part))
                {
                    return true;
                }

                if (seen.Add(part))
                {
                    pending.Push(part);
                }
            }
        }
        return false;
    }

    private IEnumerable<ITypeSymbol> PartsOf(ITypeSymbol type)
    {
        if (!_models.TryGetValue(key: type, value: out var model))
        {
            return [];
        }
        return model.Properties.Select(x => x.Collection?.Item ?? x.Value);
    }
}
