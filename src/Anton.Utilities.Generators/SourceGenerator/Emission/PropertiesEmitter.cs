using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <param name="Type">The type of the member that stands for the property.</param>
/// <param name="LastArgument">What its constructor needs besides what every property has. Null when nothing.</param>
internal readonly record struct PropertyKind(string Type, string? LastArgument);

/// <summary>Writes the class that has every property of a type as a value.</summary>
internal sealed class PropertiesEmitter(EmissionContext context)
{
    private const string Runtime = EmissionContext.Operations;
    private readonly CopyWriter _copies = new(context);

    public string Emit(LayeredTypeModel model)
    {
        var type = model.Type;
        var members = context.PropertiesOf(model);
        string accessibility = context.ClassNames.Accessibility(type);
        var properties = model.Properties.Where(members.Has).ToArray();
        using var writer = context.StartFile(type);
        writer.WriteLine();
        writer.WriteLine($"/// <summary>The properties of {EmissionContext.Documented(type)}, to read, change and reset them in any object.</summary>");
        writer.WriteLine($"{accessibility} static class {members.Name}");
        using (writer.WriteBlock())
        {
            WriteListOperations(writer: writer, members: members, properties: properties);
            foreach (var property in properties)
            {
                WriteProperty(
                    writer: writer,
                    model: model,
                    members: members,
                    property: property);
                writer.WriteLine();
            }

            // Static members get their values in order, so this one is last.
            string all = string.Join(separator: ", ", properties.Select(members.MemberOf));
            writer.WriteLine("/// <summary>All of them, in the order in which they merge.</summary>");
            writer.WriteLine($"public static {Runtime}.PropertySet<{type.FullName()}> {members.AllMember} {{ get; }} = new({all});");
        }
        return writer.ToString();
    }

    private void WriteListOperations(
        IndentedTextWriter writer,
        PropertiesClass members,
        IEnumerable<PropertyModel> properties)
    {
        foreach (var property in properties.Where(x => HasListProperty(x) && !x.IsKeyedList))
        {
            var item = property.Collection!.Item;
            string type = $"{Runtime}.PlainListOperations<{item.DeclaredName()}>";
            string copy = _copies.CopyItem(item) ?? "";
            writer.WriteLine($"private static readonly {type} {members.ListField(property)} = new({copy});");
            writer.WriteLine();
        }
    }

    private void WriteProperty(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        PropertiesClass members,
        PropertyModel property)
    {
        var (propertyType, lastArgument) = Kind(
            model: model,
            members: members,
            property: property);
        string owner = property.Symbol.EscapedName();
        string setter = context.Objects.Assign(
            target: "owner",
            property: property.Symbol,
            value: "value!");
        writer.WriteLine($"/// <inheritdoc cref=\"{EmissionContext.DocumentedReference(property.Symbol)}\"/>");
        writer.WriteLine($"{property.Symbol.MemberAccessibility()} static {propertyType} {members.MemberOf(property)} {{ get; }} = new(");
        writer.IncreaseIndent();
        writer.WriteLine($"name: \"{property.Symbol.Name}\",");
        writer.WriteLine($"get: static owner => owner.{owner},");
        writer.WriteLine($"set: static (owner, value) => {setter.TrimEnd(';')},");
        writer.Write($"unset: {Unset(model: model, property: property)}");
        if (lastArgument is not null)
        {
            writer.WriteLine(",");
            writer.Write(lastArgument);
        }
        writer.WriteLine(");");
        writer.DecreaseIndent();
    }

    private PropertyKind Kind(
        LayeredTypeModel model,
        PropertiesClass members,
        PropertyModel property)
    {
        string owner = model.Type.FullName();
        if (HasListProperty(property))
        {
            var item = property.Collection!.Item;
            string itemName = item.DeclaredName();
            string list = property.IsKeyedList
                ? context.KeyedListInstance(item)
                : members.ListField(property);
            string listType = $"{Runtime}.ListProperty<{owner}, {itemName}>";
            string listOperations = $"operations: static () => {list}";
            return new(Type: listType, LastArgument: listOperations);
        }

        string value = property.Symbol.Type.FullName();
        string valueType = $"{Runtime}.ValueProperty<{owner}, {value}>";
        if (property.Shape == MergeShape.Replace)
        {
            return new(Type: valueType, LastArgument: null);
        }

        if (HasObjectProperty(property))
        {
            string operations = context.OperationsInstance(property.Value);
            string objectType = $"{Runtime}.ObjectProperty<{owner}, {value}>";
            string objectOperations = $"operations: static () => {operations}";
            return new(Type: objectType, LastArgument: objectOperations);
        }

        string source = property.IsNullableStruct ? "present" : "value";
        string copied = _copies.Copy(property: property, value: source);
        if (property.IsNullableStruct)
        {
            copied = $"value is {{ }} present ? {copied} : value";
        }

        string copy = $"copy: static value => {copied}";
        return new(Type: valueType, LastArgument: copy);
    }

    /// <summary>Whether the property can change item by item.</summary>
    public static bool HasListProperty(PropertyModel property)
    {
        if (property.IsKeyedList)
        {
            return true;
        }

        bool isCopiedList = property is { Collection.Kind: CollectionKind.List, Shape: MergeShape.ReplaceCopy };
        return isCopiedList;
    }

    private bool HasObjectProperty(PropertyModel property)
    {
        bool isObject = property is { Shape: MergeShape.Operations, IsKeyedList: false, Value.IsReferenceType: true };
        if (!isObject)
        {
            return false;
        }

        if (LayeredTypes.IsHierarchyRoot(property.Value))
        {
            return false;
        }

        bool isLayered = context.Module.LayeredTypes.IsLayered(property.Value);
        return isLayered;
    }

    private string Unset(LayeredTypeModel model, PropertyModel property)
    {
        // Without its key an object can't be found in its list again.
        bool canReset = CanReset(property);
        if (!canReset)
        {
            return "null";
        }

        if (property.Unset == UnsetForm.Null)
        {
            return "static () => null";
        }
        return $"static () => {context.OperationsInstance(model.Type)}.Empty().{property.Name}";
    }

    public static bool CanReset(PropertyModel property)
    {
        if (property.Symbol.HasAttribute(RuntimeNames.Key))
        {
            return false;
        }

        bool hasUnset = property.Unset is not (UnsetForm.Never or UnsetForm.Undefined);
        return hasUnset;
    }
}
