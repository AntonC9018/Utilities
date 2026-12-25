using System.Diagnostics.CodeAnalysis;

namespace Anton.Utilities.BasicOperations;

/// <summary>A property of <typeparamref name="TOwner"/>, or one inside its objects.</summary>
public abstract class Property<TOwner> where TOwner : class
{
    private protected Property(PropertyPath path)
    {
        Path = path;
    }

    public PropertyPath Path { get; }
    public abstract Type ValueType { get; }

    /// <summary>False for a property that always has a value, like a number that can't be null.</summary>
    public abstract bool CanReset { get; }

    /// <summary>Leaves the property as if nothing had set it.</summary>
    public abstract void Reset(TOwner owner, OperationContext context = default);

    /// <summary>Gives the visitor the property with the type of its value.</summary>
    public abstract TResult Accept<TResult>(IPropertyVisitor<TOwner, TResult> visitor);

    /// <summary>The same property, reached from an object that holds the owner.</summary>
    internal abstract Property<TRoot> Inside<TRoot>(ObjectProperty<TRoot, TOwner> outer) where TRoot : class;

    internal virtual Property<TOwner>? FindInside(ReadOnlySpan<char> path, StringComparison comparison) => null;

    public override string ToString() => $"{typeof(TOwner).Name}.{Path}";
}

public interface IPropertyVisitor<TOwner, out TResult> where TOwner : class
{
    TResult Visit<TValue>(Property<TOwner, TValue> property);

    /// <summary>Called for lists, which can also change item by item.</summary>
    TResult VisitList<TItem>(ListProperty<TOwner, TItem> property) => Visit(property);
}

/// <typeparam name="TOwner">The class that has the property.</typeparam>
/// <typeparam name="TValue">
/// The declared type. A reference can still be null while nothing has set the property.
/// </typeparam>
public abstract class Property<TOwner, TValue> : Property<TOwner> where TOwner : class
{
    private readonly Func<TOwner, TValue?> _get;
    private readonly Action<TOwner, TValue?> _set;
    private readonly Func<TValue?>? _unset;
    private readonly Func<TValue, TValue>? _copy;
    private readonly Func<TOwner, bool>? _hasParent;

    private protected Property(PropertyParts<TOwner, TValue> parts) : base(parts.Path)
    {
        _get = parts.Get;
        _set = parts.Set;
        _unset = parts.Unset;
        _copy = parts.Copy;
        _hasParent = parts.HasParent;
    }

    public sealed override Type ValueType => typeof(TValue);
    public sealed override bool CanReset => _unset is not null;

    /// <summary>Returns the default when an object on the way to the property is missing.</summary>
    public TValue? Get(TOwner owner) => _get(owner);

    /// <summary>
    /// Sets the property to a copy of the value, or to the value itself when it can't change.
    /// Creates the objects that are missing on the way to the property.
    /// </summary>
    /// <exception cref="PropertyNotNullableException">
    /// The value is null, and the property is never null, even when nothing has set it.
    /// </exception>
    public void Set(
        TOwner owner,
        TValue? value,
        OperationContext context = default)
    {
        if (value is null && IsNeverNull())
        {
            throw new PropertyNotNullableException(ToString());
        }

        var stored = value;
        if (value is not null && _copy is not null)
        {
            stored = _copy(value);
        }

        if (context.Notes is not null)
        {
            context.In(Path).NoteSet(old: _get(owner), value: stored);
        }
        _set(arg1: owner, arg2: stored);
    }

    public sealed override void Reset(TOwner owner, OperationContext context = default)
    {
        if (_unset is null)
        {
            throw new PropertyNotResettableException(ToString());
        }

        var old = _get(owner);
        context.In(Path).NoteReset(old);

        // Setting it would create the missing object, and nothing in that is set anyway.
        if (HasParent(owner))
        {
            _set(arg1: owner, arg2: _unset());
        }
    }

    private bool IsNeverNull() => _unset is not null && _unset() is not null;

    /// <summary>Whether the object with the property itself is there.</summary>
    private bool HasParent(TOwner owner)
    {
        if (_hasParent is null)
        {
            return true;
        }

        bool ret = _hasParent(owner);
        return ret;
    }

    public override TResult Accept<TResult>(IPropertyVisitor<TOwner, TResult> visitor) => visitor.Visit(this);

    internal abstract override Property<TRoot, TValue> Inside<TRoot>(ObjectProperty<TRoot, TOwner> outer);

    /// <summary>What the setter gets, without a copy or a note.</summary>
    private protected void Store(TOwner owner, TValue? value) => _set(arg1: owner, arg2: value);

    private protected PropertyParts<TRoot, TValue> PartsInside<TRoot>(ObjectProperty<TRoot, TOwner> outer)
        where TRoot : class
    {
        return new()
        {
            Path = outer.Path.Append(Path),
            Get = root => outer.Get(root) is { } owner ? _get(owner) : default,
            Set = (root, value) => _set(arg1: outer.GetOrCreate(root), arg2: value),
            Unset = _unset,
            Copy = _copy,
            HasParent = root => outer.Get(root) is { } owner && HasParent(owner),
        };
    }
}

/// <summary>A property whose value is only ever replaced whole.</summary>
public sealed class ValueProperty<TOwner, TValue> : Property<TOwner, TValue> where TOwner : class
{
    /// <param name="unset">
    /// Returns the value that means that nothing has set the property. Null when it has none.
    /// </param>
    /// <param name="copy">Copies a value that could change later. Null when it can be shared.</param>
    public ValueProperty(
        string name,
        Func<TOwner, TValue?> get,
        Action<TOwner, TValue?> set,
        Func<TValue?>? unset,
        Func<TValue, TValue>? copy = null)
        : base(new()
        {
            Path = PropertyPath.Root.Property(name),
            Get = get,
            Set = set,
            Unset = unset,
            Copy = copy,
        })
    {
    }

    private ValueProperty(PropertyParts<TOwner, TValue> parts) : base(parts)
    {
    }

    internal override ValueProperty<TRoot, TValue> Inside<TRoot>(ObjectProperty<TRoot, TOwner> outer) => new(PartsInside(outer));
}

/// <summary>What a property is made of.</summary>
[SuppressMessage(
    category: "Design",
    checkId: "CA1815",
    Justification = "Only passed to a constructor.")]
internal readonly struct PropertyParts<TOwner, TValue> where TOwner : class
{
    public required PropertyPath Path { get; init; }
    public required Func<TOwner, TValue?> Get { get; init; }
    public required Action<TOwner, TValue?> Set { get; init; }
    public required Func<TValue?>? Unset { get; init; }
    public required Func<TValue, TValue>? Copy { get; init; }

    /// <summary>
    /// Whether the objects on the way to the property are there. Null when it is a property of the
    /// owner itself.
    /// </summary>
    public Func<TOwner, bool>? HasParent { get; init; }
}
