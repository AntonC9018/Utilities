using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes expressions that copy values, so that layers don't share what can change.</summary>
internal sealed class CopyWriter(EmissionContext context)
{
    /// <summary>
    /// Whether generated code knows how to copy the value. It doesn't when only handwritten code
    /// works with the property.
    /// </summary>
    public bool CanCopy(PropertyModel property)
    {
        if (property.Shape == MergeShape.Operations)
        {
            var type = property.IsKeyedList ? property.Collection!.Item : property.Value;
            bool hasOperations = context.OperationsClass(type) is not null;
            return hasOperations;
        }

        if (property.Collection is not { } collection)
        {
            return true;
        }

        if (property.Shape == MergeShape.ReplaceCopy)
        {
            bool canCopyItems = CanCopyItems(collection);
            return canCopyItems;
        }

        // Anything else that holds a collection would be shared.
        if (collection.IsCopied || collection.Kind == CollectionKind.Unsupported)
        {
            return false;
        }

        var item = collection.Item.WithoutNullable();
        bool holdsCollection = Collections.Find(item) is { IsCopied: true };
        if (holdsCollection)
        {
            return false;
        }
        return true;
    }

    private bool CanCopyItems(CollectionModel collection)
    {
        var item = collection.Item.WithoutNullable();
        if (Collections.Find(item) is { } inner)
        {
            bool canCopyInner = inner.IsCopied && CanCopyItems(inner);
            return canCopyInner;
        }

        if (!context.Module.LayeredTypes.IsLayered(item))
        {
            return true;
        }

        bool hasOperations = context.OperationsClass(item) is not null;
        return hasOperations;
    }

    /// <param name="value">An expression without side effects that isn't null.</param>
    public string Copy(PropertyModel property, string value)
    {
        if (property.Shape == MergeShape.Replace)
        {
            return value;
        }

        if (property.IsKeyedList)
        {
            return $"{context.KeyedListInstance(property.Collection!.Item)}.Copy({value})";
        }

        if (property.Shape == MergeShape.Operations)
        {
            return $"{context.OperationsInstance(property.Value)}.Copy({value})";
        }

        return CopyCollection(
            type: property.Value,
            collection: property.Collection!,
            value: value,
            depth: 0);
    }

    /// <summary>Writes a function that copies an item. Null when layers can share it.</summary>
    public string? CopyItem(ITypeSymbol item) => CopyItem(item: item, depth: 0);

    private string CopyCollection(
        ITypeSymbol type,
        CollectionModel collection,
        string value,
        int depth)
    {
        string typeName = type.FullName();
        if (CopyItem(item: collection.Item, depth: depth) is { } copy)
        {
            return $"{EmissionContext.Operations}.CopyHelper.{collection.Kind}({value}, {copy})";
        }

        return collection.Kind switch
        {
            CollectionKind.Array => $"({typeName}) {value}.Clone()",
            CollectionKind.HashSet or CollectionKind.Dictionary => $"new {typeName}({value}, {value}.Comparer)",
            _ => $"new {typeName}({value})",
        };
    }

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
            copy = $"{context.OperationsInstance(type)}.Copy({variable})";
        }

        if (copy is null)
        {
            return null;
        }
        return $"static x{depth} => x{depth} is {{ }} {variable} ? {copy} : x{depth}";
    }
}
