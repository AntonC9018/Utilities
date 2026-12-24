using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

internal sealed class DiagnosticBag(Compilation compilation)
{
    private readonly ImmutableArray<DiagnosticInfo>.Builder _items = ImmutableArray.CreateBuilder<DiagnosticInfo>();

    public bool IsEmpty => _items.Count == 0;

    /// <summary>Symbols of other projects are reported there, so they are skipped here.</summary>
    public void Report(
        DiagnosticDescriptor descriptor,
        ISymbol symbol,
        params string[] arguments)
    {
        if (!symbol.ContainingAssembly.Is(compilation.Assembly))
        {
            return;
        }

        var allArguments = new object[arguments.Length + 1];
        allArguments[0] = DisplayName(symbol);
        arguments.CopyTo(array: allArguments, index: 1);
        _items.Add(DiagnosticInfo.Create(
            descriptor: descriptor,
            symbol: symbol,
            args: allArguments));
    }

    /// <summary>Reports a message that doesn't start with the name of the symbol.</summary>
    public void ReportAt(
        DiagnosticDescriptor descriptor,
        ISymbol symbol,
        params string[] arguments)
    {
        if (!symbol.ContainingAssembly.Is(compilation.Assembly))
        {
            return;
        }

        var diagnostic = DiagnosticInfo.Create(
            descriptor: descriptor,
            symbol: symbol,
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
