namespace Anton.Utilities.BasicOperations;

/// <summary>Changes a list of an object directly, and notes every change.</summary>
public readonly struct ListEditor<TOwner, TItem>(
    ListProperty<TOwner, TItem> property,
    TOwner owner,
    OperationContext context)
    where TOwner : class
{
    /// <summary>The current items. Null when nothing has set the list.</summary>
    public IReadOnlyList<TItem>? Items => property.Get(owner);

    /// <summary>Replaces the list with a copy of this one.</summary>
    public void Set(List<TItem>? items)
    {
        property.Set(
            owner: owner,
            value: items,
            context: context);
    }

    /// <inheritdoc cref="ListProperty{TOwner,TItem}.Add"/>
    public void Add(TItem item)
    {
        property.Add(
            owner: owner,
            item: item,
            context: context);
    }

    /// <inheritdoc cref="ListProperty{TOwner,TItem}.Remove"/>
    public bool Remove(TItem item)
    {
        return property.Remove(
            owner: owner,
            item: item,
            context: context);
    }

    /// <inheritdoc cref="ListProperty{TOwner,TItem}.RemoveAll"/>
    public int RemoveAll(Predicate<TItem> match)
    {
        return property.RemoveAll(
            owner: owner,
            match: match,
            context: context);
    }

    /// <inheritdoc cref="ListProperty{TOwner,TItem}.Clear"/>
    public void Clear() => property.Clear(owner: owner, context: context);

    /// <inheritdoc cref="Property{TOwner}.Reset"/>
    public void Reset() => property.Reset(owner: owner, context: context);
}
