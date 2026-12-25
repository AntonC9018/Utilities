using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Anton.Utilities.Layers.Json;

/// <summary>
/// Combines the serialized forms of all registered projects, and adds the registered types of open
/// hierarchies to their roots.
/// </summary>
internal sealed class LayeredJsonResolver : IJsonTypeInfoResolver
{
    private readonly IJsonTypeInfoResolver[] _modules;
    private readonly ILookup<Type, HierarchyMember> _hierarchies;

    public LayeredJsonResolver(IReadOnlyCollection<LayeredJsonModule> modules)
    {
        _modules = modules.Select(x => x.Resolver).ToArray();
        _hierarchies = modules
            .SelectMany(x => x.HierarchyMembers)
            .ToLookup(keySelector: x => x.Root, elementSelector: x => x);
    }

    public static void Configure(JsonSerializerOptions options, IReadOnlyCollection<LayeredJsonModule> modules)
    {
        options.RespectRequiredConstructorParameters = true;
        options.TypeInfoResolverChain.Insert(index: 0, item: new LayeredJsonResolver(modules));
    }

    public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        var ret = FindTypeInfo(type: type, options: options);
        if (ret?.Kind == JsonTypeInfoKind.Object && _hierarchies.Contains(type))
        {
            ret.PolymorphismOptions = CreatePolymorphismOptions(type);
        }
        return ret;
    }

    private JsonTypeInfo? FindTypeInfo(Type type, JsonSerializerOptions options)
    {
        // The project that declares the type knows more about it, like members others can't access.
        var ordered = _modules.OrderByDescending(x => x.GetType().Assembly == type.Assembly);
        foreach (var module in ordered)
        {
            if (module.GetTypeInfo(type: type, options: options) is { } ret)
            {
                return ret;
            }
        }
        return null;
    }

    private JsonPolymorphismOptions CreatePolymorphismOptions(Type root)
    {
        var ret = new JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "$type",
            IgnoreUnrecognizedTypeDiscriminators = false,
        };
        var names = new HashSet<string>();
        foreach (var member in _hierarchies[root])
        {
            if (!names.Add(member.Name))
            {
                throw new DuplicateHierarchyMemberException(root: root, name: member.Name);
            }
            ret.DerivedTypes.Add(new(derivedType: member.Type, typeDiscriminator: member.Name));
        }
        return ret;
    }
}
