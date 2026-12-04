using System.Collections;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Anton.Utilities.RichText;

public interface IRichTextVisitor
{
    void VisitPlainText(PlainText node);
    void VisitStyledText(StyledText node);
    void VisitHref(Href node);
    void VisitRichText(RichText node);
    void VisitMultilineCodeBlock(MultilineCodeBlock node);
    void VisitUnknown(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        throw new UnhandledRichTextNodeException(node.GetType());
    }
}

public static class RichTextNodeExtensions
{
    public static void Accept<TVisitor>(this IRichTextNode node, ref TVisitor visitor)
        where TVisitor : IRichTextVisitor, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(node);
        switch (node)
        {
            case PlainText plainText:
                visitor.VisitPlainText(plainText);
                break;
            case StyledText styledText:
                visitor.VisitStyledText(styledText);
                break;
            case Href href:
                visitor.VisitHref(href);
                break;
            case RichText richText:
                visitor.VisitRichText(richText);
                break;
            case MultilineCodeBlock codeBlock:
                visitor.VisitMultilineCodeBlock(codeBlock);
                break;
            default:
                visitor.VisitUnknown(node);
                break;
        }
    }
}

public delegate void DefaultVisit(IRichTextNode node, RichTextVisitor visitor);
public delegate DefaultVisit Visit(DefaultVisit next);
public delegate void DefaultVisit<T>(T node, RichTextVisitor visitor);
public delegate DefaultVisit<T> Visit<T>(DefaultVisit<T> next);
public delegate IEnumerator<IRichTextNode> GetChildren(IRichTextNode node);
public delegate IEnumerator<IRichTextNode> GetChildren<T>(T node);

public sealed class RichTextVisitationMapBuilder
{
    private abstract class ImplBase
    {
        public abstract ImplBase Clone();
        public abstract RichTextVisitationMap.Impl Build(RichTextVisitationMapBuilder builder);
    }

    private sealed class Impl<T> : ImplBase
        where T : IRichTextNode
    {
        public DefaultVisit<T>? Default;
        public GetChildren<T>? GetChildren;
        public readonly List<Visit<T>> Overrides = new(1);

        public override ImplBase Clone()
        {
            var copy = new Impl<T>
            {
                Default = Default,
                GetChildren = GetChildren,
            };
            copy.Overrides.AddRange(Overrides);
            return copy;
        }

        public override RichTextVisitationMap.Impl Build(RichTextVisitationMapBuilder builder)
        {
            return builder.HandleList(this);
        }
    }

    private bool _wrapUnhandledInEach;
    private DefaultVisit? _unhandled;
    private List<Visit>? _each;
    private readonly Dictionary<Type, ImplBase> _impls;

    public RichTextVisitationMapBuilder(RichTextVisitationMapBuilder other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _wrapUnhandledInEach = other._wrapUnhandledInEach;
        _unhandled = other._unhandled;
        _each = other._each is { } each
            ? [.. each]
            : null;
        _impls = new Dictionary<Type, ImplBase>(other._impls.Count);
        foreach (var (type, impl) in other._impls)
        {
            _impls.Add(type, impl.Clone());
        }
    }

    public RichTextVisitationMapBuilder()
    {
        _impls = new();
    }

    private Impl<T> GetOrAdd<T>()
        where T : IRichTextNode
    {
        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(
            _impls,
            typeof(T),
            out bool exists);
        if (!exists)
        {
            slot = new Impl<T>();
        }

        return (Impl<T>) slot!;
    }

    public RichTextVisitationMapBuilder Children<T>(GetChildren<T> func)
        where T : IRichTextNode
    {
        ArgumentNullException.ThrowIfNull(func);
        var impl = GetOrAdd<T>();
        impl.GetChildren = func;
        return this;
    }

    public RichTextVisitationMapBuilder OnUnhandled(DefaultVisit func)
    {
        ArgumentNullException.ThrowIfNull(func);
        _unhandled = func;
        return this;
    }

    public RichTextVisitationMapBuilder IgnoreUnhandled()
    {
        _unhandled = static (_, _) => { };
        return this;
    }

    public RichTextVisitationMapBuilder WrapUnhandled(bool value = true)
    {
        _wrapUnhandledInEach = value;
        return this;
    }

    public RichTextVisitationMapBuilder SetDefault<T>(DefaultVisit<T> func)
        where T : IRichTextNode
    {
        ArgumentNullException.ThrowIfNull(func);
        var impl = GetOrAdd<T>();
        impl.Default = func;
        return this;
    }

    public RichTextVisitationMapBuilder Default<T>()
        where T : IRichTextNode
    {
        _ = GetOrAdd<T>();
        return this;
    }

    public RichTextVisitationMapBuilder DefaultDoNothing<T>()
        where T : IRichTextNode
    {
        return SetDefault<T>(static (_, _) => { });
    }

    public RichTextVisitationMapBuilder Override<T>(Visit<T> func)
        where T : IRichTextNode
    {
        ArgumentNullException.ThrowIfNull(func);
        var impl = GetOrAdd<T>();
        impl.Overrides.Add(func);
        return this;
    }

    public RichTextVisitationMapBuilder Each(Visit func)
    {
        ArgumentNullException.ThrowIfNull(func);
        _each ??= new();
        _each.Add(func);
        return this;
    }

    public RichTextVisitationMapBuilder Copy() => new(this);

    public RichTextVisitationMap Build()
    {
        var unhandled = _unhandled ?? (static (node, _) =>
        {
            throw new UnhandledRichTextNodeException(node.GetType());
        });
        if (_wrapUnhandledInEach)
        {
            unhandled = WrapWithEach(unhandled);
        }

        var handlers = new Dictionary<Type, RichTextVisitationMap.Impl>(_impls.Count);
        foreach (var (type, impl) in _impls)
        {
            handlers.Add(type, impl.Build(this));
        }

        return new(unhandled, handlers.ToFrozenDictionary());
    }

    private DefaultVisit WrapWithEach(DefaultVisit handler)
    {
        if (_each is { } each)
        {
            for (int i = each.Count - 1; i >= 0; i--)
            {
                handler = each[i](handler);
            }
        }

        return handler;
    }

    private RichTextVisitationMap.Impl HandleList<T>(Impl<T> list)
        where T : IRichTextNode
    {
        var overrides = CollectionsMarshal.AsSpan(list.Overrides);
        var current = list.Default;

        GetChildren? getChildrenRet = null;
        if (list.GetChildren is { } getChildren)
        {
            getChildrenRet = node => getChildren((T) node);
            current ??= (node, visitor) =>
            {
                using var children = getChildren(node);
                while (true)
                {
                    if (visitor.Data.Action != VisitationAction.Recurse)
                    {
                        return;
                    }

                    if (!children.MoveNext())
                    {
                        return;
                    }

                    visitor.Visit(children.Current);
                }
            };
        }

        current ??= static (_, _) => { };

        foreach (var visitOverride in overrides)
        {
            current = visitOverride(current);
        }

        DefaultVisit untypedVisit = (node, visitor) => current((T) node, visitor);
        untypedVisit = WrapWithEach(untypedVisit);

        return new(
            Visit: untypedVisit,
            GetChildren: getChildrenRet);
    }
}

public sealed class RichTextVisitationMap
{
    internal readonly record struct Impl(DefaultVisit Visit, GetChildren? GetChildren);

    private readonly DefaultVisit _onUnhandled;
    private readonly FrozenDictionary<Type, Impl> _impls;
    private static readonly CompletedEnumeratorT CompletedEnumerator = new();

    private sealed class CompletedEnumeratorT : IEnumerator<IRichTextNode>
    {
        public bool MoveNext() => false;
        public void Reset()
        {
        }

        public IRichTextNode Current => throw new InvalidOperationException("Enumeration has not started or has already finished.");
        object? IEnumerator.Current => Current;
        public void Dispose()
        {
        }
    }

    internal RichTextVisitationMap(
        DefaultVisit onUnhandled,
        FrozenDictionary<Type, Impl> impls)
    {
        _impls = impls;
        _onUnhandled = onUnhandled;
    }

    public DefaultVisit GetHandler(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_impls.TryGetValue(type, out var impl))
        {
            return impl.Visit;
        }

        return _onUnhandled;
    }

    public IEnumerator<IRichTextNode> GetChildren(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var type = node.GetType();
        if (_impls.TryGetValue(type, out var impl))
        {
            if (impl.GetChildren is { } getChildren)
            {
                return getChildren(node);
            }
        }

        return CompletedEnumerator;
    }

    public RichTextVisitor CreateVisitor()
    {
        return new(this, new());
    }

    public RichTextVisitor CreateVisitor(VisitationContextData contextData)
    {
        ArgumentNullException.ThrowIfNull(contextData);
        return new(this, contextData);
    }
}

public readonly record struct Key(string Value)
{
    public override string ToString() => Value;
}
public readonly record struct Key<T>(Key Value);

public enum VisitationAction
{
    Recurse,
    Default = Recurse,
    Stop,
}

public sealed class VisitationContextData
{
    private struct Entry(Key key)
    {
        public readonly Key Key = key;
        public object? Value;
    }

    private readonly List<Entry> _values = new();
    public VisitationAction Action { get; set; }

    public void Clear()
    {
        _values.Clear();
        Action = VisitationAction.Recurse;
    }

    private int _visitDepth;

    internal bool BeginVisit()
    {
        bool isRootVisit = _visitDepth == 0;
        if (isRootVisit)
        {
            Action = VisitationAction.Recurse;
        }
        _visitDepth++;
        return isRootVisit;
    }

    internal void EndVisit(bool isRootVisit)
    {
        _visitDepth--;
        Debug.Assert(_visitDepth >= 0);
        if (isRootVisit)
        {
            Debug.Assert(_visitDepth == 0);
        }
    }

    public void Set<T>(Key<T> key, T value)
    {
        ref var slot = ref GetOrAddSlot(key.Value);
        slot = value;
    }

    public T GetOrAdd<T>(Key<T> key, Func<T> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ref object? existing = ref GetRef(key.Value, out bool exists);
        if (exists)
        {
            return (T) existing!;
        }

        var created = factory();
        ref object? checkAgain = ref GetRef(key.Value, out bool addedByFactory);
        if (addedByFactory)
        {
            throw new InvalidOperationException(
                "A GetOrAdd factory must not reentrantly add the same key.");
        }
        _ = ref checkAgain;
        AddRef(key.Value) = created;
        return created;
    }

    public void Add<T>(Key<T> key, T value)
    {
        _ = ref GetRef(key.Value, out bool exists);
        if (exists)
        {
            throw new VisitationContextKeyAlreadyAddedException(key.Value);
        }

        AddRef(key.Value) = value;
    }

    public void Reset<T>(Key<T> key, T value)
    {
        ref var slot = ref GetRef(key.Value, out bool exists);
        if (!exists)
        {
            throw VisitationContextKeyNotFoundException.CannotReset(key.Value);
        }

        slot = value;
    }

    public T Get<T>(Key<T> key)
    {
        ref object? obj = ref GetRef(key.Value, out bool exists);
        if (!exists)
        {
            throw VisitationContextKeyNotFoundException.CannotGet(key.Value);
        }

        return (T) obj!;
    }

    public bool TryGet<T>(Key<T> key, [MaybeNullWhen(false)] out T value)
    {
        ref object? obj = ref GetRef(key.Value, out bool exists);
        if (!exists)
        {
            value = default;
        }
        else
        {
            value = (T) obj!;
        }

        return exists;
    }

    private ref object? GetOrAddSlot(Key key)
    {
        ref object? obj = ref GetRef(key, out bool exists);
        if (exists)
        {
            return ref obj;
        }

        return ref AddRef(key);
    }

    private ref object? AddRef(Key key)
    {
        _values.Add(new Entry(key));
        return ref CollectionsMarshal.AsSpan(_values)[^1].Value;
    }

    private ref object? GetRef(Key key, out bool exists)
    {
        var span = CollectionsMarshal.AsSpan(_values);
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].Key == key)
            {
                exists = true;
                return ref span[i].Value;
            }
        }

        exists = false;
        return ref Unsafe.NullRef<object?>();
    }
}

public readonly struct RichTextVisitor
{
    private readonly RichTextVisitationMap _visitationMap;
    public VisitationContextData Data { get; }

    public RichTextVisitor(
        RichTextVisitationMap visitationMap,
        VisitationContextData data)
    {
        ArgumentNullException.ThrowIfNull(visitationMap);
        ArgumentNullException.ThrowIfNull(data);
        _visitationMap = visitationMap;
        Data = data;
    }

    public void Visit(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Debug.Assert(_visitationMap is not null, "RichTextVisitor must be created with a RichTextVisitationMap.");
        bool isRootVisit = Data.BeginVisit();
        try
        {
            var type = node.GetType();
            var handler = _visitationMap.GetHandler(type);
            handler(node, this);
        }
        finally
        {
            Data.EndVisit(isRootVisit);
        }
    }

    public IEnumerator<IRichTextNode> GetChildren(IRichTextNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Debug.Assert(_visitationMap is not null, "RichTextVisitor must be created with a RichTextVisitationMap.");
        return _visitationMap.GetChildren(node);
    }
}

public static class RichTextVisitorDefaults
{
    public static StringBuilder GetOutput(this RichTextVisitor visitor)
    {
        return visitor.Data.Get(OutputKey);
    }

    public static StringBuilder AddOutput(this RichTextVisitor visitor)
    {
        var sb = new StringBuilder();
        visitor.Data.Add(OutputKey, sb);
        return sb;
    }

    private static IEnumerator<IRichTextNode> GetChildren(RichText rt)
    {
        Debug.Assert(!rt.Items.IsDefault, "RichText.Items must not be default.");
        return ((IEnumerable<IRichTextNode>) rt.Items).GetEnumerator();
    }

    public static RichTextVisitationMapBuilder CreateBuilder()
    {
        return new RichTextVisitationMapBuilder()
            .Children<Href>(static node => SingleItemEnumerator.Create(node.Text))
            .Children<RichText>(GetChildren);
    }

    public static readonly Key<StringBuilder> OutputKey = new(new("Output"));
}
