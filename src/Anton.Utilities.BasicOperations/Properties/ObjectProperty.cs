namespace Anton.Utilities.BasicOperations;

/// <summary>A property that holds an object with properties of its own.</summary>
public sealed class ObjectProperty<TOwner, TValue> : Property<TOwner, TValue>
    where TOwner : class
    where TValue : class
{
    private readonly Func<IObjectOperations<TValue>> _operations;

    /// <param name="operations">
    /// A function, because two classes can hold each other and their static fields then need each
    /// other too.
    /// </param>
    public ObjectProperty(
        string name,
        Func<TOwner, TValue?> get,
        Action<TOwner, TValue?> set,
        Func<TValue?>? unset,
        Func<IObjectOperations<TValue>> operations)
        : base(new()
        {
            Path = PropertyPath.Root.Property(name),
            Get = get,
            Set = set,
            Unset = unset,
            Copy = x => operations().Copy(x),
        })
    {
        _operations = operations;
    }

    private ObjectProperty(PropertyParts<TOwner, TValue> parts, Func<IObjectOperations<TValue>> operations)
        : base(parts)
    {
        _operations = operations;
    }

    public IObjectOperations<TValue> Operations => _operations();

    /// <summary>The property of the object inside, reached from the owner of this one.</summary>
    public Property<TOwner, TNext> Then<TNext>(Property<TValue, TNext> inner) => inner.Inside(this);

    public ListProperty<TOwner, TItem> Then<TItem>(ListProperty<TValue, TItem> inner) => inner.Inside(this);

    public ObjectProperty<TOwner, TNext> Then<TNext>(ObjectProperty<TValue, TNext> inner) where TNext : class
    {
        return inner.Inside(this);
    }

    /// <summary>The object, which is created when nothing has set it yet.</summary>
    public TValue GetOrCreate(TOwner owner)
    {
        if (Get(owner) is { } value)
        {
            return value;
        }

        var ret = Operations.Empty() ?? throw new EmptyValueMissingException(typeof(TValue));
        Store(owner: owner, value: ret);
        return ret;
    }

    internal override ObjectProperty<TRoot, TValue> Inside<TRoot>(ObjectProperty<TRoot, TOwner> outer)
    {
        return new(parts: PartsInside(outer), operations: _operations);
    }

    internal override Property<TOwner>? FindInside(ReadOnlySpan<char> path, StringComparison comparison)
    {
        var inner = Operations.Properties.Find(path: path, comparison: comparison);
        if (inner is null)
        {
            return null;
        }
        return inner.Inside(this);
    }
}
