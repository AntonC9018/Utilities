using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// The names in a generated editor. The properties get their own names before anything else that the
/// editor needs.
/// </summary>
internal sealed class EditorNames
{
    private readonly MemberNames _names;
    private readonly Dictionary<IPropertySymbol, string> _properties = new(SymbolEqualityComparer.Default);

    public EditorNames(string className, IEnumerable<IPropertySymbol> properties)
    {
        _names = new(className);
        foreach (var property in properties)
        {
            string name = _names.Unique(property.Name);
            _properties.Add(key: property, value: name);
        }

        Owner = _names.Unique("owner");
        Context = _names.Unique("context");
    }

    /// <summary>The parameter with the object that changes.</summary>
    public string Owner { get; }

    /// <summary>The parameter that says where to note the changes.</summary>
    public string Context { get; }

    public string Of(PropertyModel property) => _properties[property.Symbol];
    public string Unique(string name) => _names.Unique(name);
}
