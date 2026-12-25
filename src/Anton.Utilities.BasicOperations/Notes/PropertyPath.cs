using System.Text;

namespace Anton.Utilities.BasicOperations;

/// <summary>
/// The way from an object to a value inside it, through properties and items of lists. Two paths
/// are equal when they lead to the same place, where items are the same when their keys are.
/// </summary>
public abstract class PropertyPath : IEquatable<PropertyPath>
{
    private PropertyPath(PropertyPath? parent)
    {
        Parent = parent;
    }

    /// <summary>The object itself.</summary>
    public static PropertyPath Root { get; } = new RootPath();

    /// <summary>Null for <see cref="Root"/>.</summary>
    public PropertyPath? Parent { get; }

    public PropertyPath Property(string name) => new PropertySegment(parent: this, name: name);

    public PropertyPath Item<T>(T item, IEqualityComparer<T> comparer)
    {
        return new ItemSegment<T>(
            parent: this,
            item: item,
            comparer: comparer);
    }

    /// <summary>Continues this path with one that starts where this one ends.</summary>
    public PropertyPath Append(PropertyPath relative)
    {
        if (ReferenceEquals(objA: this, objB: Root))
        {
            return relative;
        }

        if (relative.Parent is not { } parent)
        {
            return this;
        }
        return relative.WithParent(Append(parent));
    }

    /// <summary>Whether the path is the other one, or leads to something inside it.</summary>
    public bool StartsWith(PropertyPath other)
    {
        for (var current = this; current is not null; current = current.Parent)
        {
            if (current.Equals(other))
            {
                return true;
            }
        }
        return false;
    }

    public bool Equals(PropertyPath? other)
    {
        if (ReferenceEquals(objA: this, objB: other))
        {
            return true;
        }

        if (other is null || !SegmentEquals(other))
        {
            return false;
        }

        bool ret = Equals(objA: Parent, objB: other.Parent);
        return ret;
    }

    public sealed override bool Equals(object? obj) => Equals(obj as PropertyPath);
    public sealed override int GetHashCode() => HashCode.Combine(value1: Parent, value2: SegmentHashCode());

    /// <summary>Text like <c>Lessons[Algebra].Time</c>. Empty for <see cref="Root"/>.</summary>
    public sealed override string ToString()
    {
        var ret = new StringBuilder();
        Write(ret);
        return ret.ToString();
    }

    private protected abstract PropertyPath WithParent(PropertyPath parent);
    private protected abstract bool SegmentEquals(PropertyPath other);
    private protected abstract int SegmentHashCode();
    private protected abstract void WriteSegment(StringBuilder output);

    private void Write(StringBuilder output)
    {
        Parent?.Write(output);
        WriteSegment(output);
    }

    private sealed class RootPath() : PropertyPath(parent: null)
    {
        private protected override PropertyPath WithParent(PropertyPath parent) => parent;
        private protected override bool SegmentEquals(PropertyPath other) => other is RootPath;
        private protected override int SegmentHashCode() => 0;

        private protected override void WriteSegment(StringBuilder output)
        {
        }
    }

    private sealed class PropertySegment(PropertyPath parent, string name) : PropertyPath(parent)
    {
        private readonly string _name = name;

        private protected override PropertyPath WithParent(PropertyPath parent) => new PropertySegment(parent: parent, name: _name);
        private protected override bool SegmentEquals(PropertyPath other) => other is PropertySegment property && property._name == _name;
        private protected override int SegmentHashCode() => _name.GetHashCode(StringComparison.Ordinal);

        private protected override void WriteSegment(StringBuilder output)
        {
            if (output.Length > 0)
            {
                _ = output.Append('.');
            }
            _ = output.Append(_name);
        }
    }

    private sealed class ItemSegment<T>(
        PropertyPath parent,
        T item,
        IEqualityComparer<T> comparer)
        : PropertyPath(parent)
    {
        private readonly T _item = item;

        private protected override PropertyPath WithParent(PropertyPath parent)
        {
            return new ItemSegment<T>(
                parent: parent,
                item: _item,
                comparer: comparer);
        }

        private protected override bool SegmentEquals(PropertyPath other)
        {
            return other is ItemSegment<T> segment && comparer.Equals(x: segment._item, y: _item);
        }

        private protected override int SegmentHashCode() => _item is null ? 0 : comparer.GetHashCode(_item);

        private protected override void WriteSegment(StringBuilder output)
        {
            string? text = comparer is IKeyEqualityComparer<T> keys ? keys.KeyText(_item) : _item?.ToString();
            _ = output
                .Append('[')
                .Append(text)
                .Append(']');
        }
    }
}
