using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData;

/// <summary>One concrete type of an open hierarchy.</summary>
public abstract class OpenHierarchyMember
{
    private protected OpenHierarchyMember(Type root, Type type)
    {
        Root = root;
        Type = type;
    }

    public Type Root { get; }
    public Type Type { get; }

    /// <summary>What tells the type apart in the serialized form.</summary>
    public string Name => Type.Name;
}

/// <summary>Calls the operations of the concrete type for a value known by its root type.</summary>
internal abstract class OpenHierarchyMember<TRoot>(Type type) : OpenHierarchyMember(root: typeof(TRoot), type: type)
    where TRoot : class
{
    public abstract TRoot Merge(
        IServiceProvider services,
        TRoot from,
        TRoot into);

    public abstract TRoot Copy(IServiceProvider services, TRoot from);

    public abstract bool KeyEquals(
        IServiceProvider services,
        TRoot x,
        TRoot y);

    public abstract int GetKeyHashCode(IServiceProvider services, TRoot value);
}

internal sealed class OpenHierarchyMember<TRoot, T>() : OpenHierarchyMember<TRoot>(typeof(T))
    where TRoot : class
    where T : class, TRoot
{
    public override TRoot Merge(
        IServiceProvider services,
        TRoot from,
        TRoot into)
    {
        var merger = services.GetRequiredService<IMerger<T>>();
        return merger.Merge(from: (T) from, into: (T) into);
    }

    public override TRoot Copy(IServiceProvider services, TRoot from)
    {
        var operations = services.GetRequiredService<IBasicOperations<T>>();
        return operations.Copy((T) from);
    }

    public override bool KeyEquals(
        IServiceProvider services,
        TRoot x,
        TRoot y)
    {
        var comparer = Comparer(services);
        return comparer.Equals(x: (T) x, y: (T) y);
    }

    public override int GetKeyHashCode(IServiceProvider services, TRoot value)
    {
        var comparer = Comparer(services);
        return comparer.GetHashCode((T) value);
    }

    private static IKeyEqualityComparer<T> Comparer(IServiceProvider services)
    {
        if (services.GetService<IKeyEqualityComparer<T>>() is not { } comparer)
        {
            throw new LayeredItemKeyMissingException(typeof(T));
        }
        return comparer;
    }
}

/// <summary>
/// Merges values of the same concrete type and replaces a value of another one. Items of a list
/// have equal keys only when their types match, unless the root type has a key of its own.
/// </summary>
internal sealed class OpenHierarchyOperations<TRoot>
    : IMerger<TRoot>,
        IBasicOperations<TRoot>,
        IKeyEqualityComparer<TRoot>
    where TRoot : class
{
    private readonly IServiceProvider _services;
    private readonly Dictionary<Type, OpenHierarchyMember<TRoot>> _members = [];

    public OpenHierarchyOperations(IServiceProvider services, IEnumerable<OpenHierarchyMember<TRoot>> members)
    {
        _services = services;
        foreach (var member in members)
        {
            _members.Add(key: member.Type, value: member);
        }
    }

    public TRoot? Empty() => null;
    public TRoot? Reset(TRoot? item) => null;

    public TRoot Copy(TRoot from)
    {
        var member = MemberOf(from);
        return member.Copy(services: _services, from: from);
    }

    public TRoot Merge(TRoot from, TRoot? into)
    {
        if (into is null || from.GetType() != into.GetType())
        {
            return Copy(from);
        }

        var member = MemberOf(from);
        return member.Merge(
            services: _services,
            from: from,
            into: into);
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
        bool ret = member.KeyEquals(
            services: _services,
            x: x,
            y: y);
        return ret;
    }

    public int GetHashCode(TRoot obj)
    {
        var member = MemberOf(obj);
        int keyHash = member.GetKeyHashCode(services: _services, value: obj);
        return HashCode.Combine(value1: obj.GetType(), value2: keyHash);
    }

    private OpenHierarchyMember<TRoot> MemberOf(TRoot value)
    {
        var type = value.GetType();
        return _members.GetValueOrDefault(type)
            ?? throw new HierarchyMemberNotRegisteredException(root: typeof(TRoot), type: type);
    }
}
