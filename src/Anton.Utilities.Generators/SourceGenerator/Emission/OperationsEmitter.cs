using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// Writes the class that merges, copies and resets the values of one type. Handwritten parts are
/// called from it, so that everything else only has to know this one class.
/// </summary>
internal sealed class OperationsEmitter(EmissionContext context)
{
    private const string Runtime = EmissionContext.Operations;
    private readonly CopyWriter _copies = new(context);

    public string Emit(OperationsModel model)
    {
        var type = model.Type;
        string typeName = type.FullName();
        string name = context.ClassNames.Name(type: type, suffix: GeneratedNames.OperationsSuffix);
        bool hasKeyedList = HasKeys(model) && type.IsReferenceType;
        using var writer = context.StartFile(type);
        writer.WriteLine();
        writer.WriteLine($"/// <summary>Merges, copies and resets values of {EmissionContext.Documented(type)}.</summary>");
        writer.WriteLine($"{context.ClassNames.Accessibility(type)} sealed class {name}");
        writer.WriteLine($"    : {Interfaces(model)}");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"private {name}()");
            using (writer.WriteBlock())
            {
            }

            writer.WriteLine();
            writer.WriteLine($"public static {name} Instance {{ get; }} = new();");
            if (hasKeyedList)
            {
                writer.WriteLine();
                writer.WriteLine("/// <summary>Merges lists of such values by their keys.</summary>");
                writer.WriteLine($"public static {Runtime}.KeyedListOperations<{typeName}> List {{ get; }} = new(Instance, Instance, Instance);");
            }

            if (model.Layered is not null)
            {
                string all = context.PropertiesOf(model.Layered).All;
                writer.WriteLine();
                writer.WriteLine($"public {Runtime}.PropertySet<{typeName}> Properties => {all};");
            }

            WriteMerge(writer: writer, model: model);
            WriteCopy(writer: writer, model: model);
            WriteReset(writer: writer, model: model);
            WriteEmpty(writer: writer, model: model);
            WriteKeys(writer: writer, model: model);
        }
        return writer.ToString();
    }

    private string Interfaces(OperationsModel model)
    {
        string type = model.Type.FullName();
        string ret = $"{Runtime}.IMerger<{type}>, {Runtime}.IBasicOperations<{type}>";
        if (model.Layered is not null)
        {
            ret = $"{Runtime}.IObjectOperations<{type}>";
        }

        if (HasKeys(model))
        {
            ret += $", {Runtime}.IKeyEqualityComparer<{type}>";
        }
        return ret;
    }

    private bool HasKeys(OperationsModel model)
    {
        // The members of a hierarchy can have keys when the root says nothing about it.
        return context.HasKey(model.Type) || LayeredTypes.IsHierarchyRoot(model.Type);
    }

    private string? HandwrittenMerger(ITypeSymbol type)
    {
        var implementation = context.Module.LayeredTypes.MergerOf(type);
        return Handwritten(
            implementation: implementation,
            service: "IMerger",
            type: type);
    }

    private string? HandwrittenOperations(ITypeSymbol type)
    {
        var implementation = context.Module.LayeredTypes.OperationsOf(type);
        return Handwritten(
            implementation: implementation,
            service: "IBasicOperations",
            type: type);
    }

    private string? HandwrittenComparer(ITypeSymbol type)
    {
        var implementation = context.Module.LayeredTypes.KeyComparerOf(type);
        return Handwritten(
            implementation: implementation,
            service: "IKeyEqualityComparer",
            type: type);
    }

    private string? Handwritten(
        INamedTypeSymbol? implementation,
        string service,
        ITypeSymbol type)
    {
        if (implementation is null)
        {
            return null;
        }

        string typeName = type.FullName();
        return context.Handwritten.Instance(implementation: implementation, service: $"{Runtime}.{service}<{typeName}>");
    }

    /// <summary>What works with the type when this project adds only a part.</summary>
    private string Fallback(ITypeSymbol type)
    {
        if (context.Module.LayeredTypes.Referenced(type) is { } referenced)
        {
            return $"{referenced.Class.FullName()}.Instance";
        }

        // The members of an immutable hierarchy only replace each other too.
        if (LayeredTypes.IsHierarchyRoot(type) && !LayeredTypes.IsImmutable(type))
        {
            return $"{Runtime}.OpenHierarchyOperations<{type.FullName()}>.Instance";
        }
        return $"{Runtime}.ImmutableOperations<{type.FullName()}>.Instance";
    }

    private static string Nullable(ITypeSymbol type) => type.IsValueType ? type.FullName() : $"{type.FullName()}?";

    private void WriteMerge(IndentedTextWriter writer, OperationsModel model)
    {
        string type = model.Type.FullName();
        writer.WriteLine();
        writer.WriteLine($"public {type} Merge({type} from, {Nullable(model.Type)} into, {Runtime}.OperationContext context)");
        using (writer.WriteBlock())
        {
            if (HandwrittenMerger(model.Type) is { } merger)
            {
                writer.WriteLine($"return {merger}.Merge(from, into, context);");
            }
            else if (model.Layered is { } layered)
            {
                WriteGeneratedMerge(writer: writer, model: layered);
            }
            else if (HandwrittenOperations(model.Type) is not null)
            {
                writer.WriteLine("var ret = Copy(from);");
                writer.WriteLine($"context.NoteSet<{type}>(into, ret);");
                writer.WriteLine("return ret;");
            }
            else
            {
                writer.WriteLine($"return {Fallback(model.Type)}.Merge(from, into, context);");
            }
        }
    }

    private void WriteGeneratedMerge(IndentedTextWriter writer, LayeredTypeModel model)
    {
        context.RecursiveTypes.WriteStackCheck(writer: writer, type: model.Type);
        if (model.Roles.Merge is { } merge)
        {
            string name = merge.EscapedName();
            string last = "";
            if (merge.TakesContext())
            {
                last = ", context";
            }
            else
            {
                // The method can't say what it changes.
                writer.WriteLine("context.NoteMerged();");
            }

            string call = merge.IsStatic
                ? $"{model.Type.FullName()}.{name}(from, into{last})"
                : $"from.{name}(into{last})";
            writer.WriteLine($"return {call};");
            return;
        }

        WriteTypeCheck(writer: writer, model: model);
        writer.WriteLine("if (into is null)");
        using (writer.WriteBlock())
        {
            writer.WriteLine("into = Empty();");
            writer.WriteLine("context.NoteCreated(into);");
        }
        for (int i = 0; i < model.Properties.Length; i++)
        {
            WritePropertyMerge(
                writer: writer,
                model: model,
                property: model.Properties[i],
                index: i);
        }
        writer.WriteLine("return into;");
    }

    /// <summary>The generated code would lose what a derived type adds.</summary>
    private static void WriteTypeCheck(IndentedTextWriter writer, LayeredTypeModel model)
    {
        if (!model.Type.IsSealed)
        {
            writer.WriteLine($"{Runtime}.CopyHelper.ThrowIfDerived<{model.Type.FullName()}>(from);");
        }
    }

    private void WritePropertyMerge(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        PropertyModel property,
        int index)
    {
        string source = $"from.{property.Name}";
        string variable = $"value{index}";
        string? condition = property.Unset switch
        {
            UnsetForm.Null or UnsetForm.EmptyObject => $"{source} is {{ }} {variable}",
            UnsetForm.OptionalWrapper => $"{source}.HasValue",
            UnsetForm.EmptyCollection => $"{source} is {{ {HasItems(property.Collection!)} }} {variable}",
            _ => null,
        };
        bool hasVariable = condition is not null && property.Unset != UnsetForm.OptionalWrapper;
        string value = hasVariable ? variable : source;
        if (condition is null)
        {
            WriteMergedValue(
                writer: writer,
                model: model,
                property: property,
                value: value,
                index: index);
            return;
        }

        writer.WriteLine($"if ({condition})");
        using (writer.WriteBlock())
        {
            WriteMergedValue(
                writer: writer,
                model: model,
                property: property,
                value: value,
                index: index);
        }
    }

    /// <summary>Writes a pattern for a collection that sets the property.</summary>
    public static string HasItems(CollectionModel collection)
    {
        return collection.Kind switch
        {
            CollectionKind.Array => "Length: > 0",
            CollectionKind.ImmutableArray => "IsDefaultOrEmpty: false",
            _ => "Count: > 0",
        };
    }

    private void WriteMergedValue(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        PropertyModel property,
        string value,
        int index)
    {
        string current = $"into.{property.Name}";
        string inside = Inside(model: model, property: property);
        if (property.MergeMethod is { } method)
        {
            string last = "";
            if (method.TakesContext())
            {
                last = $", {inside}";
            }
            else
            {
                writer.WriteLine($"{inside}.NoteMerged();");
            }

            string declaringType = method.ContainingType.FullName();
            string methodName = method.EscapedName();
            Assign($"{declaringType}.{methodName}({value}, {current}{last})");
            return;
        }

        if (property.Shape != MergeShape.Operations)
        {
            WriteReplacement(
                writer: writer,
                model: model,
                property: property,
                value: value,
                index: index);
            return;
        }

        if (property.IsNullableStruct)
        {
            current += ".GetValueOrDefault()";
        }

        if (!property.IsKeyedList)
        {
            string operations = context.OperationsInstance(property.Value);
            Assign($"{operations}.Merge({value}, {current}, {inside})");
            return;
        }

        string list = context.KeyedListInstance(property.Collection!.Item);
        string merged = $"{list}.Merge({value}, {current}, {inside})";
        if (property.Unset != UnsetForm.Null)
        {
            Assign(merged);
            return;
        }

        // An empty list that isn't null says that there are no items.
        writer.WriteLine($"if ({value}.Count == 0)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"{inside}.NoteCleared({current});");
            string typeName = property.Value.FullName();
            Assign($"new {typeName}()");
        }
        writer.WriteLine("else");
        using (writer.WriteBlock())
        {
            Assign(merged);
        }
        return;

        void Assign(string assigned)
        {
            string assignment = context.Objects.Assign(
                target: "into",
                property: property.Symbol,
                value: assigned);
            writer.WriteLine(assignment);
        }
    }

    private string Inside(LayeredTypeModel model, PropertyModel property)
    {
        string path = context.PropertiesOf(model).Path(property);
        return $"context.In({path})";
    }

    private void WriteReplacement(
        IndentedTextWriter writer,
        LayeredTypeModel model,
        PropertyModel property,
        string value,
        int index)
    {
        string stored = _copies.Copy(property: property, value: value);
        if (stored != value)
        {
            // The note has to show the value that ends up in the object.
            string variable = $"copy{index}";
            writer.WriteLine($"{property.Value.FullName()} {variable} = {stored};");
            stored = variable;
        }

        string type = property.Symbol.Type.FullName();
        string note = property.Symbol.HasAttribute(RuntimeNames.Key) ? "NoteKey" : "NoteSet";
        string inside = Inside(model: model, property: property);
        writer.WriteLine($"{inside}.{note}<{type}>(into.{property.Name}, {stored});");

        string assignment = context.Objects.Assign(
            target: "into",
            property: property.Symbol,
            value: stored);
        writer.WriteLine(assignment);
    }

    private void WriteCopy(IndentedTextWriter writer, OperationsModel model)
    {
        string type = model.Type.FullName();
        writer.WriteLine();
        writer.WriteLine($"public {type} Copy({type} from)");
        using (writer.WriteBlock())
        {
            if (HandwrittenOperations(model.Type) is { } operations)
            {
                writer.WriteLine($"return {operations}.Copy(from);");
            }
            else if (model.Layered is { } layered)
            {
                WriteGeneratedCopy(writer: writer, model: layered);
            }
            else if (HandwrittenMerger(model.Type) is { } merger && !KnowsHowToCopy(model.Type))
            {
                // Merging into nothing copies, because the result can't share anything with a layer.
                writer.WriteLine($"return {merger}.Merge(from, default, default);");
            }
            else
            {
                writer.WriteLine($"return {Fallback(model.Type)}.Copy(from);");
            }
        }
    }

    private bool KnowsHowToCopy(ITypeSymbol type)
    {
        return LayeredTypes.IsHierarchyRoot(type) || context.Module.LayeredTypes.Referenced(type) is not null;
    }

    private void WriteGeneratedCopy(IndentedTextWriter writer, LayeredTypeModel model)
    {
        context.RecursiveTypes.WriteStackCheck(writer: writer, type: model.Type);
        if (model.Roles.Copy is { } copy)
        {
            string name = copy.EscapedName();
            string call = copy.IsStatic
                ? $"{model.Type.FullName()}.{name}(from)"
                : $"from.{name}()";
            writer.WriteLine($"return {call};");
            return;
        }

        WriteTypeCheck(writer: writer, model: model);
        writer.WriteLine("var ret = Empty();");
        for (int i = 0; i < model.Properties.Length; i++)
        {
            WritePropertyCopy(
                writer: writer,
                property: model.Properties[i],
                variable: $"value{i}");
        }
        writer.WriteLine("return ret;");
    }

    private void WritePropertyCopy(
        IndentedTextWriter writer,
        PropertyModel property,
        string variable)
    {
        string source = $"from.{property.Name}";
        if (property.Shape == MergeShape.Replace)
        {
            writer.WriteLine(Assignment(source));
            return;
        }

        writer.WriteLine($"if ({source} is {{ }} {variable})");
        using (writer.WriteBlock())
        {
            string copied = _copies.Copy(property: property, value: variable);
            writer.WriteLine(Assignment(copied));
        }
        writer.WriteLine("else");
        using (writer.WriteBlock())
        {
            writer.WriteLine(Assignment("default!"));
        }
        return;

        string Assignment(string value)
        {
            return context.Objects.Assign(
                target: "ret",
                property: property.Symbol,
                value: value);
        }
    }

    private void WriteReset(IndentedTextWriter writer, OperationsModel model)
    {
        string type = Nullable(model.Type);
        writer.WriteLine();
        writer.WriteLine($"public {type} Reset({type} item)");
        using (writer.WriteBlock())
        {
            if (HandwrittenOperations(model.Type) is { } operations)
            {
                writer.WriteLine($"return {operations}.Reset(item);");
            }
            else if (model.Layered is { } layered)
            {
                WriteGeneratedReset(writer: writer, model: layered);
            }
            else
            {
                writer.WriteLine($"return {Fallback(model.Type)}.Reset(item);");
            }
        }
    }

    private void WriteGeneratedReset(IndentedTextWriter writer, LayeredTypeModel model)
    {
        writer.WriteLine("if (item is null)");
        using (writer.WriteBlock())
        {
            writer.WriteLine("return null;");
        }

        if (model.Roles.Reset is { } reset)
        {
            string name = reset.EscapedName();
            if (reset.IsStatic)
            {
                writer.WriteLine($"return {model.Type.FullName()}.{name}(item);");
                return;
            }

            if (!reset.ReturnsVoid)
            {
                writer.WriteLine($"return item.{name}();");
                return;
            }

            writer.WriteLine($"item.{name}();");
            writer.WriteLine("return item;");
            return;
        }

        writer.WriteLine("var empty = Empty();");
        foreach (var property in model.Properties)
        {
            string assignment = context.Objects.Assign(
                target: "item",
                property: property.Symbol,
                value: $"empty.{property.Name}");
            writer.WriteLine(assignment);
        }
        writer.WriteLine("return item;");
    }

    private void WriteEmpty(IndentedTextWriter writer, OperationsModel model)
    {
        string type = model.Type.FullName();
        writer.WriteLine();
        string? handwritten = HandwrittenOperations(model.Type);
        if (model.Layered is not { } layered)
        {
            string operations = handwritten ?? Fallback(model.Type);
            writer.WriteLine($"public {Nullable(model.Type)} Empty() => {operations}.Empty();");
            return;
        }

        string empty;
        if (handwritten is not null)
        {
            // Handwritten operations know how the object starts.
            empty = $"{handwritten}.Empty() ?? throw new {Runtime}.EmptyValueMissingException(typeof({type}))";
        }
        else if (layered.Roles.Empty is { } method)
        {
            empty = $"{type}.{method.EscapedName()}()";
        }
        else if (layered.Constructor is { } constructor)
        {
            empty = context.Objects.CreateEmpty(constructor);
        }
        else
        {
            // The analysis has reported it, so this is only here to not add errors of its own.
            empty = $"throw new {Runtime}.EmptyValueMissingException(typeof({type}))";
        }
        writer.WriteLine($"public {type} Empty() => {empty};");
    }

    private void WriteKeys(IndentedTextWriter writer, OperationsModel model)
    {
        var types = context.Module.LayeredTypes;
        if (HandwrittenComparer(model.Type) is { } comparer)
        {
            KeyEmitter.WriteForwarded(
                writer: writer,
                type: model.Type,
                comparer: comparer);
        }
        else if (model.Key is { } key)
        {
            KeyEmitter.WriteGenerated(writer: writer, key: key);
        }
        else if (HasKeys(model))
        {
            string known = types.Referenced(model.Type) is { } referenced
                ? $"{referenced.Class.FullName()}.Instance"
                : $"{Runtime}.OpenHierarchyOperations<{model.Type.FullName()}>.Instance";
            KeyEmitter.WriteForwarded(
                writer: writer,
                type: model.Type,
                comparer: known);
        }
    }
}
