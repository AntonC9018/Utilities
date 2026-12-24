using Anton.Utilities.LayeredData.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.LayeredData.Generators.Emission;

/// <summary>Writes how one layered type merges, copies and resets.</summary>
internal sealed class OperationsEmitter(EmissionContext context)
{
    public string Emit(LayeredTypeModel model)
    {
        string type = model.Type.FullName();
        string name = context.OperationsName(model.Type);
        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine($"internal sealed class {name}(global::System.IServiceProvider services)");
        writer.WriteLine($"    : {EmissionContext.Runtime}.IMerger<{type}>, {EmissionContext.Runtime}.IBasicOperations<{type}>");
        using (writer.WriteBlock())
        {
            writer.WriteLine("private readonly global::System.IServiceProvider _services = services;");
            writer.WriteLine();
            writer.WriteLine($"public {type} Merge({type} from, {type}? into)");
            using (writer.WriteBlock())
            {
                WriteMerge(writer: writer, model: model);
            }

            writer.WriteLine();
            writer.WriteLine($"public {type} Copy({type} from)");
            using (writer.WriteBlock())
            {
                WriteCopy(writer: writer, model: model);
            }

            writer.WriteLine();
            writer.WriteLine($"public {type}? Reset({type}? item)");
            using (writer.WriteBlock())
            {
                WriteReset(writer: writer, model: model);
            }

            writer.WriteLine();
            writer.WriteLine($"public {type} Empty() => {Empty(model)};");
        }
        return writer.ToString();
    }

    private string Empty(LayeredTypeModel model)
    {
        // Handwritten operations know how the object starts.
        bool isHandwritten = context.Module.LayeredTypes.HasHandwrittenOperations(model.Type);
        if (isHandwritten)
        {
            string service = context.Service(kind: "Operations", type: model.Type);
            return $"{service}.Empty()!";
        }

        if (model.Roles.Empty is { } empty)
        {
            return $"{model.Type.FullName()}.{empty.EscapedName()}()";
        }

        // Without a constructor something handwritten has to create the object.
        if (model.Constructor is not { } constructor)
        {
            string operations = context.Service(kind: "Operations", type: model.Type);
            return $"{operations}.Empty()!";
        }

        return context.Objects.CreateEmpty(constructor);
    }

    /// <summary>The generated code would lose what a derived type adds.</summary>
    private static void WriteTypeCheck(IndentedTextWriter writer, LayeredTypeModel model)
    {
        if (!model.Type.IsSealed)
        {
            writer.WriteLine($"{EmissionContext.Runtime}.LayeredCopy.ThrowIfDerived<{model.Type.FullName()}>(from);");
        }
    }

    private void WriteMerge(IndentedTextWriter writer, LayeredTypeModel model)
    {
        if (model.Roles.Merge is { } merge)
        {
            string name = merge.EscapedName();
            string call = merge.IsStatic
                ? $"{model.Type.FullName()}.{name}(from, into)"
                : $"from.{name}(into)";
            writer.WriteLine($"return {call};");
            return;
        }

        WriteTypeCheck(writer: writer, model: model);
        writer.WriteLine("into ??= Empty();");
        for (int i = 0; i < model.Properties.Length; i++)
        {
            WritePropertyMerge(
                writer: writer,
                property: model.Properties[i],
                variable: $"value{i}");
        }
        writer.WriteLine("return into;");
    }

    private void WritePropertyMerge(
        IndentedTextWriter writer,
        PropertyModel property,
        string variable)
    {
        string source = $"from.{property.Name}";
        string? condition = property.Unset switch
        {
            UnsetForm.Null or UnsetForm.EmptyObject => $"{source} is {{ }} {variable}",
            UnsetForm.OptionalWrapper => $"{source}.HasValue",
            UnsetForm.EmptyCollection => $"{source} is {{ {HasItems(property.Collection!)} }} {variable}",
            _ => null,
        };
        bool hasVariable = condition is not null && property.Unset != UnsetForm.OptionalWrapper;
        string value = hasVariable ? variable : source;
        string merged = MergeExpression(property: property, value: value);
        string assignment = context.Objects.Assign(
            target: "into",
            property: property.Symbol,
            value: merged);
        if (condition is null)
        {
            writer.WriteLine(assignment);
            return;
        }

        writer.WriteLine($"if ({condition})");
        using (writer.WriteBlock())
        {
            writer.WriteLine(assignment);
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

    private string MergeExpression(PropertyModel property, string value)
    {
        string current = $"into.{property.Name}";
        if (property.MergeMethod is { } method)
        {
            return $"{method.ContainingType.FullName()}.{method.EscapedName()}({value}, {current})";
        }

        if (property.Shape != MergeShape.Operations)
        {
            return CopyExpression(property: property, value: value);
        }

        if (property.IsNullableStruct)
        {
            current += ".GetValueOrDefault()";
        }
        string merger = context.Service(kind: "Merger", type: property.Value);
        string merged = $"{merger}.Merge({value}, {current})";
        bool canClear = property is { IsKeyedList: true, Unset: UnsetForm.Null };
        if (canClear)
        {
            return $"{value}.Count == 0 ? new {property.Value.FullName()}() : {merged}";
        }
        return merged;
    }

    private string CopyExpression(PropertyModel property, string value)
    {
        if (property.Shape == MergeShape.Replace)
        {
            return value;
        }

        if (property.Shape == MergeShape.Operations)
        {
            if (property.CopiesWithOperations)
            {
                string operations = context.Service(kind: "Operations", type: property.Value);
                return $"{operations}.Copy({value})";
            }

            // Merging into nothing copies, because results may not share anything with a layer.
            string merger = context.Service(kind: "Merger", type: property.Value);
            return $"{merger}.Merge({value}, default)";
        }

        return CopyCollection(
            type: property.Value,
            collection: property.Collection!,
            value: value,
            depth: 0);
    }

    private string CopyCollection(
        ITypeSymbol type,
        CollectionModel collection,
        string value,
        int depth)
    {
        string typeName = type.FullName();
        if (CopyItem(item: collection.Item, depth: depth) is { } copy)
        {
            return $"{EmissionContext.Runtime}.LayeredCopy.{collection.Kind}({value}, {copy})";
        }

        return collection.Kind switch
        {
            CollectionKind.Array => $"({typeName}) {value}.Clone()",
            CollectionKind.HashSet or CollectionKind.Dictionary => $"new {typeName}({value}, {value}.Comparer)",
            _ => $"new {typeName}({value})",
        };
    }

    /// <summary>Writes a function that copies an item. Null when layers can share it.</summary>
    private string? CopyItem(ITypeSymbol item, int depth)
    {
        var type = item.WithoutNullable();
        string variable = $"item{depth}";
        string? copy = null;
        if (Collections.Find(type) is { IsCopied: true } collection)
        {
            copy = CopyCollection(
                type: type,
                collection: collection,
                value: variable,
                depth: depth + 1);
        }
        else if (context.Module.LayeredTypes.IsLayered(type))
        {
            string operations = context.Service(kind: "Operations", type: type);
            copy = $"{operations}.Copy({variable})";
        }

        if (copy is null)
        {
            return null;
        }
        return $"x{depth} => x{depth} is {{ }} {variable} ? {copy} : x{depth}";
    }

    private void WriteCopy(IndentedTextWriter writer, LayeredTypeModel model)
    {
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
            string copied = CopyExpression(property: property, value: variable);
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

    private void WriteReset(IndentedTextWriter writer, LayeredTypeModel model)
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
}
