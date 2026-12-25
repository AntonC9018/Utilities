using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the struct that changes an object directly, and notes every change.</summary>
internal sealed class EditorEmitter(EmissionContext context)
{
    private const string Runtime = EmissionContext.Operations;

    public string Emit(LayeredTypeModel model)
    {
        var type = model.Type;
        string typeName = type.FullName();
        string documented = EmissionContext.Documented(type);
        string accessibility = context.ClassNames.Accessibility(type);
        string name = context.ClassNames.Name(type: type, suffix: GeneratedNames.EditorSuffix);
        var names = new EditorNames(className: name, properties: MembersOf(model));
        using var writer = context.StartFile(type);
        writer.WriteLine();
        writer.WriteLine($"/// <summary>Changes an object of {documented} directly, and notes every change.</summary>");
        writer.WriteLine($"{accessibility} readonly struct {name}({typeName} {names.Owner}, {Runtime}.OperationContext {names.Context})");
        using (writer.WriteBlock())
        {
            WriteMembers(writer: writer, model: model, names: names);
        }

        string extensions = context.ClassNames.Name(type: type, suffix: GeneratedNames.EditorExtensionsSuffix);
        writer.WriteLine();
        writer.WriteLine($"{accessibility} static class {extensions}");
        using (writer.WriteBlock())
        {
            WriteExtensions(writer: writer, model: model, editor: name);
        }
        return writer.ToString();
    }

    private void WriteMembers(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        EditorNames names)
    {
        var members = context.PropertiesOf(model);
        string owner = names.Owner;
        string contextName = names.Context;
        string value = names.Unique("Value");
        writer.WriteLine("/// <summary>The object that changes.</summary>");
        writer.WriteLine($"public {model.Type.FullName()} {value} => {owner};");
        foreach (var property in model.Properties.Where(members.Has))
        {
            string reference = members.Reference(property);
            string typeName = property.Symbol.Type.DeclaredName();
            string accessibility = property.Symbol.MemberAccessibility();
            writer.WriteLine();
            if (PropertiesEmitter.HasListProperty(property))
            {
                string item = property.Collection!.Item.DeclaredName();
                string memberName = names.Of(property);
                writer.WriteLine(Inherited(property));
                writer.WriteLine($"{accessibility} {Runtime}.ListEditor<{model.Type.FullName()}, {item}> {memberName} => new({reference}, {owner}, {contextName});");
                continue;
            }

            bool isKey = property.Symbol.HasAttribute(RuntimeNames.Key);
            if (property.Shape == MergeShape.Replace)
            {
                string memberName = names.Of(property);
                writer.WriteLine(Inherited(property));
                if (isKey)
                {
                    writer.WriteLine($"{accessibility} {typeName} {memberName} => {owner}.{property.Name};");
                    continue;
                }

                string path = members.Path(property);
                WriteValue(
                    writer: writer,
                    property: property,
                    declaration: $"{accessibility} {typeName} {memberName}",
                    path: path,
                    names: names);
            }
            else
            {
                string setter = names.Unique($"Set{property.Symbol.Name}");
                writer.WriteLine($"/// <summary>Replaces <see cref=\"{Reference(property)}\"/> with a copy of the value.</summary>");
                writer.WriteLine($"{accessibility} void {setter}({typeName} value) => {reference}.Set({owner}, value, {contextName});");
            }

            if (PropertiesEmitter.CanReset(property))
            {
                string reset = names.Unique($"Reset{property.Symbol.Name}");
                writer.WriteLine();
                writer.WriteLine($"/// <summary>Leaves <see cref=\"{Reference(property)}\"/> as if nothing had set it.</summary>");
                writer.WriteLine($"{accessibility} void {reset}() => {reference}.Reset({owner}, {contextName});");
            }
        }
    }

    private IPropertySymbol[] MembersOf(LayeredTypeModel model)
    {
        var members = context.PropertiesOf(model);
        return model.Properties
            .Where(members.Has)
            .Where(IsMember)
            .Select(x => x.Symbol)
            .ToArray();
    }

    /// <summary>Whether the editor has the property itself, and not only methods that change it.</summary>
    private static bool IsMember(PropertyModel property)
    {
        if (property.Shape == MergeShape.Replace)
        {
            return true;
        }

        bool isList = PropertiesEmitter.HasListProperty(property);
        return isList;
    }

    private void WriteValue(
        IndentedTextWriter writer,
        PropertyModel property,
        string declaration,
        string path,
        EditorNames names)
    {
        writer.WriteLine(declaration);
        using (writer.WriteBlock())
        {
            writer.WriteLine($"get => {names.Owner}.{property.Name};");
            writer.WriteLine("set");
            using (writer.WriteBlock())
            {
                string assignment = context.Objects.Assign(
                    target: names.Owner,
                    property: property.Symbol,
                    value: "value");
                string type = property.Symbol.Type.FullName();
                writer.WriteLine($"{names.Context}.In({path}).NoteSet<{type}>({names.Owner}.{property.Name}, value);");
                writer.WriteLine(assignment);
            }
        }
    }

    private void WriteExtensions(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        string editor)
    {
        string type = model.Type.FullName();
        writer.WriteLine("/// <summary>Changes the object itself. The context says where to note the changes.</summary>");
        writer.WriteLine($"public static {editor} Edit(this {type} value, {Runtime}.OperationContext context = default) => new(value, context);");
        bool isConfig = context.Module.Configs.Any(x => x.Type.Is(model.Type));
        if (!isConfig)
        {
            return;
        }

        const string layers = EmissionContext.Layers;
        writer.WriteLine();
        writer.WriteLine("/// <summary>Adds an update that changes the value with an editor.</summary>");
        writer.WriteLine($"public static void Edit(this {layers}.NodeDataBuilder<{type}> builder, global::System.Action<{editor}> edit)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"builder.AddUpdate(({type} value, {layers}.UpdateContext context) => edit(new(value, context.Operation)));");
        }
        writer.WriteLine();
        writer.WriteLine("/// <summary>Adds an update that changes the value with an editor, and can use what the update gets.</summary>");
        writer.WriteLine($"public static void Edit(this {layers}.NodeDataBuilder<{type}> builder, global::System.Action<{editor}, {layers}.UpdateContext> edit)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"builder.AddUpdate(({type} value, {layers}.UpdateContext context) => edit(new(value, context.Operation), context));");
        }
    }

    private static string Reference(PropertyModel property) => EmissionContext.DocumentedReference(property.Symbol);

    private static string Inherited(PropertyModel property)
    {
        string reference = Reference(property);
        return $"/// <inheritdoc cref=\"{reference}\"/>";
    }
}
