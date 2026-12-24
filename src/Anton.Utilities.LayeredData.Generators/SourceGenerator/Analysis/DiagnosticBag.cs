using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

internal sealed class DiagnosticBag(Compilation compilation)
{
    private readonly ImmutableArray<DiagnosticInfo>.Builder _items = ImmutableArray.CreateBuilder<DiagnosticInfo>();

    /// <summary>
    /// The type that is being looked at. What is wrong in its base classes of other projects is
    /// reported on it.
    /// </summary>
    public INamedTypeSymbol? Owner { get; set; }

    public void Report(
        DiagnosticDescriptor descriptor,
        ISymbol symbol,
        params string[] arguments)
    {
        if (LocationOf(symbol) is not { } location)
        {
            return;
        }

        var allArguments = new object[arguments.Length + 1];
        allArguments[0] = DisplayName(symbol);
        arguments.CopyTo(array: allArguments, index: 1);
        _items.Add(DiagnosticInfo.Create(
            descriptor: descriptor,
            symbol: location,
            args: allArguments));
    }

    /// <summary>Reports a message that doesn't start with the name of the symbol.</summary>
    public void ReportAt(
        DiagnosticDescriptor descriptor,
        ISymbol symbol,
        params string[] arguments)
    {
        if (LocationOf(symbol) is not { } location)
        {
            return;
        }

        var diagnostic = DiagnosticInfo.Create(
            descriptor: descriptor,
            symbol: location,
            args: arguments.ToArray<object>());
        _items.Add(diagnostic);
    }

    public void ReportAssembly(
        DiagnosticDescriptor descriptor,
        AttributeData attribute,
        string argument)
    {
        var diagnostic = DiagnosticInfo.Create(
            descriptor: descriptor,
            node: attribute.ApplicationSyntaxReference!.GetSyntax(),
            args: argument);
        _items.Add(diagnostic);
    }

    /// <summary>The symbol, or the own type that uses one of another project.</summary>
    private ISymbol? LocationOf(ISymbol symbol)
    {
        if (symbol.ContainingAssembly.Is(compilation.Assembly))
        {
            return symbol;
        }
        return Owner;
    }

    public ImmutableArray<DiagnosticInfo> ToImmutable() => _items.ToImmutable();

    public static string DisplayName(ISymbol symbol)
    {
        if (symbol is ITypeSymbol)
        {
            return symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        }

        string type = symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        return $"{type}.{symbol.Name}";
    }
}
