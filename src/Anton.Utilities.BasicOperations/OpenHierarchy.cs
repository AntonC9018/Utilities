using System.Collections.Concurrent;
using System.ComponentModel;

namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Merges values of the same concrete type and replaces a value of another one. Items of a list
/// have equal keys only when their types match.
/// </summary>
/// <remarks>
/// Every project adds its own types before any of its code runs, so a value that exists has its
/// type here.
/// </remarks>
public sealed class OpenHierarchyOperations<TRoot> : IMerger<TRoot>, IBasicOperations<TRoot>, IKeyEqualityComparer<TRoot>
    where TRoot : class
{
    private readonly ConcurrentDictionary<Type, Member> _members = new();

    private OpenHierarchyOperations()
    {
    }

    public static OpenHierarchyOperations<TRoot> Instance { get; } = new();

    /// <summary>Called by generated code.</summary>
    /// <param name="comparer">Null when values of the type can't be items of a merged list.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Add<T>(
        IMerger<T> merger,
        IBasicOperations<T> operations,
        IKeyEqualityComparer<T>? comparer)
        where T : class, TRoot
    {
        _members[typeof(T)] = new Member<T>(
            merger: merger,
            operations: operations,
            comparer: comparer);
    }

    public TRoot? Empty() => null;
    public TRoot? Reset(TRoot? item) => null;

    public TRoot Copy(TRoot from)
    {
        var member = MemberOf(from);
        return member.Copy(from);
    }

    public TRoot Merge(
        TRoot from,
        TRoot? into,
        OperationContext context)
    {
        if (into is not null && from.GetType() == into.GetType())
        {
            var member = MemberOf(from);
            return member.Merge(
                from: from,
                into: into,
                context: context);
        }

        var ret = Copy(from);
        context.NoteSet(old: into, value: ret);
        return ret;
    }

    public bool Equals(TRoot? x, TRoot? y)
    {
        if (ComparisonHelper.AtLeastOneIsNull(
                x: x,
                y: y,
                out bool bothNull))
        {
            return bothNull;
        }

        if (x.GetType() != y.GetType())
        {
            return false;
        }

        var member = MemberOf(x);
        bool ret = member.KeyEquals(x: x, y: y);
        return ret;
    }

    public int GetHashCode(TRoot obj)
    {
        var member = MemberOf(obj);
        int keyHash = member.KeyHashCode(obj);
        return HashCode.Combine(value1: obj.GetType(), value2: keyHash);
    }

    public ItemKey KeyOf(TRoot item)
    {
        var member = MemberOf(item);
        var key = member.KeyOf(item);
        return ItemKey.Of(new MemberKey(Type: item.GetType(), Key: key));
    }

    private Member MemberOf(TRoot value)
    {
        var type = value.GetType();
        return _members.GetValueOrDefault(type)
            ?? throw new UnknownHierarchyTypeException(root: typeof(TRoot), type: type);
    }

    /// <summary>Items of different types are different, even when their keys are equal.</summary>
    private readonly record struct MemberKey(Type Type, ItemKey Key)
    {
        public override string ToString() => Key.ToString();
    }

    private abstract class Member
    {
        public abstract TRoot Copy(TRoot from);

        public abstract TRoot Merge(
            TRoot from,
            TRoot into,
            OperationContext context);

        public abstract bool KeyEquals(TRoot x, TRoot y);
        public abstract int KeyHashCode(TRoot value);
        public abstract ItemKey KeyOf(TRoot value);
    }

    private sealed class Member<T>(
        IMerger<T> merger,
        IBasicOperations<T> operations,
        IKeyEqualityComparer<T>? comparer)
        : Member
        where T : class, TRoot
    {
        private IKeyEqualityComparer<T> Comparer => comparer ?? throw new ItemKeyMissingException(typeof(T));

        public override TRoot Copy(TRoot from) => operations.Copy((T) from);

        public override TRoot Merge(
            TRoot from,
            TRoot into,
            OperationContext context)
        {
            return merger.Merge(
                from: (T) from,
                into: (T) into,
                context: context);
        }

        public override bool KeyEquals(TRoot x, TRoot y) => Comparer.Equals(x: (T) x, y: (T) y);
        public override int KeyHashCode(TRoot value) => Comparer.GetHashCode((T) value);
        public override ItemKey KeyOf(TRoot value) => Comparer.KeyOf((T) value);
    }
}
