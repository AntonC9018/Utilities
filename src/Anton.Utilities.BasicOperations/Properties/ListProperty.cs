namespace Anton.Utilities.BasicOperations;

/// <summary>A property with a list, which can also change item by item.</summary>
public sealed class ListProperty<TOwner, TItem> : Property<TOwner, List<TItem>> where TOwner : class
{
    private readonly Func<ListOperations<TItem>> _operations;

    /// <param name="operations">
    /// A function, because the operations of the items can need the static fields of the owner.
    /// </param>
    public ListProperty(
        string name,
        Func<TOwner, List<TItem>?> get,
        Action<TOwner, List<TItem>?> set,
        Func<List<TItem>?>? unset,
        Func<ListOperations<TItem>> operations)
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

    private ListProperty(PropertyParts<TOwner, List<TItem>> parts, Func<ListOperations<TItem>> operations)
        : base(parts)
    {
        _operations = operations;
    }

    public ListOperations<TItem> Operations => _operations();

    /// <summary>Adds a copy of the item. Items with keys merge into the one with the same key.</summary>
    public void Add(
        TOwner owner,
        TItem item,
        OperationContext context = default)
    {
        if (Get(owner) is not { } list)
        {
            list = [];
            Store(owner: owner, value: list);
        }
        Operations.Add(
            list: list,
            item: item,
            context: context.In(Path));
    }

    /// <summary>Removes the items equal to this one, or with the same key when they have keys.</summary>
    /// <returns>Whether the list had such an item.</returns>
    public bool Remove(
        TOwner owner,
        TItem item,
        OperationContext context = default)
    {
        if (Get(owner) is not { } list)
        {
            return false;
        }

        bool isRemoved = Operations.Remove(
            list: list,
            item: item,
            context: context.In(Path));
        return isRemoved;
    }

    /// <returns>How many items were removed.</returns>
    public int RemoveAll(
        TOwner owner,
        Predicate<TItem> match,
        OperationContext context = default)
    {
        if (Get(owner) is not { } list)
        {
            return 0;
        }

        return Operations.RemoveAll(
            list: list,
            match: match,
            context: context.In(Path));
    }

    /// <summary>
    /// Leaves an empty list, which says that there are no items. <see cref="Property{TOwner}.Reset"/>
    /// says nothing instead.
    /// </summary>
    public void Clear(TOwner owner, OperationContext context = default)
    {
        context.In(Path).NoteCleared(Get(owner));
        Store(owner: owner, value: []);
    }

    public override TResult Accept<TResult>(IPropertyVisitor<TOwner, TResult> visitor) => visitor.VisitList(this);

    internal override ListProperty<TRoot, TItem> Inside<TRoot>(ObjectProperty<TRoot, TOwner> outer)
    {
        return new(parts: PartsInside(outer), operations: _operations);
    }
}
