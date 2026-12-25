using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>What the members are called of the class that lists the properties of a type.</summary>
internal sealed class PropertiesClass
{
    private readonly Dictionary<IPropertySymbol, string> _names = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<IPropertySymbol, string> _fields = new(SymbolEqualityComparer.Default);
    private readonly string _fullName;

    public PropertiesClass(EmissionContext context, LayeredTypeModel model)
    {
        var copies = new CopyWriter(context);
        Name = context.ClassNames.Name(type: model.Type, suffix: GeneratedNames.PropertiesSuffix);
        _fullName = context.ClassNames.FullName(type: model.Type, suffix: GeneratedNames.PropertiesSuffix);
        var names = new MemberNames(Name);

        // Handwritten code can work with properties that generated code couldn't copy into another object.
        foreach (var property in model.Properties.Where(copies.CanCopy))
        {
            string name = names.Unique(property.Symbol.Name);
            _names.Add(key: property.Symbol, value: name);
        }
        AllMember = names.Unique("All");
        foreach (var property in _names.Keys)
        {
            string field = names.Unique($"_{property.Name}Operations");
            _fields.Add(key: property, value: field);
        }
    }

    public string Name { get; }
    public string AllMember { get; }
    public string All => $"{_fullName}.{AllMember}";
    public bool Has(PropertyModel property) => _names.ContainsKey(property.Symbol);
    public string MemberOf(PropertyModel property) => _names[property.Symbol];

    public string Reference(PropertyModel property)
    {
        string member = MemberOf(property);
        return $"{_fullName}.{member}";
    }

    /// <summary>The private field with the operations of a list whose items have no keys.</summary>
    public string ListField(PropertyModel property) => _fields[property.Symbol];

    /// <summary>Writes the path of the property from its owner.</summary>
    public string Path(PropertyModel property)
    {
        if (!Has(property))
        {
            return $"{EmissionContext.Operations}.PropertyPath.Root.Property(\"{property.Symbol.Name}\")";
        }

        string reference = Reference(property);
        return $"{reference}.Path";
    }
}
