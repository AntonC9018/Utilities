using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.Layers.Json;

/// <summary>
/// What one project adds to the serialized form of layers. Generated, for a project called
/// <c>Company.Shop</c> as <c>ShopLayeredData.Json</c> in this library's own namespace.
/// </summary>
public sealed class LayeredJsonModule(
    IJsonTypeInfoResolver resolver,
    IReadOnlyList<NodeDataDescriptor> configs,
    IReadOnlyList<HierarchyMember> hierarchyMembers)
{
    public IJsonTypeInfoResolver Resolver { get; } = resolver;
    public IReadOnlyList<NodeDataDescriptor> Configs { get; } = configs;
    public IReadOnlyList<HierarchyMember> HierarchyMembers { get; } = hierarchyMembers;
}

/// <summary>A type of an open hierarchy, and what its serialized form calls it.</summary>
public sealed class HierarchyMember
{
    private HierarchyMember(
        Type root,
        Type type,
        string name)
    {
        Root = root;
        Type = type;
        Name = name;
    }

    public Type Root { get; }
    public Type Type { get; }
    public string Name { get; }

    public static HierarchyMember Create<TRoot, T>(string name)
        where TRoot : class
        where T : class, TRoot
    {
        return new(
            root: typeof(TRoot),
            type: typeof(T),
            name: name);
    }
}
