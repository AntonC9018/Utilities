using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SourceGeneration.Models;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>How a property says that its layer doesn't set it.</summary>
internal enum UnsetForm
{
    /// <summary>Null.</summary>
    Null,

    /// <summary>An optional wrapper without a value.</summary>
    OptionalWrapper,

    /// <summary>An empty collection.</summary>
    EmptyCollection,

    /// <summary>An object that sets nothing itself.</summary>
    EmptyObject,

    /// <summary>It can't: whoever creates the object has to give a value.</summary>
    Never,

    /// <summary>It can't, although a layer could need to, so only handwritten code can merge it.</summary>
    Undefined,
}

/// <summary>What happens with the value of the lower layer.</summary>
internal enum MergeShape
{
    /// <summary>It replaces the upper one, and layers share it.</summary>
    Replace,

    /// <summary>It replaces the upper one with a copy of the collection.</summary>
    ReplaceCopy,

    /// <summary>The operations of its type merge it.</summary>
    Operations,
}

internal enum CollectionKind
{
    Array,
    List,
    HashSet,
    Dictionary,
    ReadOnlySequence,
    ReadOnlySet,
    ReadOnlyDictionary,
    ImmutableArray,
    ImmutableSequence,
    ImmutableDictionary,
    Unsupported,
}

/// <param name="Item">The element, or the value of a dictionary.</param>
internal sealed record CollectionModel(
    CollectionKind Kind,
    ITypeSymbol Item,
    ITypeSymbol? DictionaryKey)
{
    public bool IsCopied
    {
        get
        {
            return Kind
                is CollectionKind.Array
                or CollectionKind.List
                or CollectionKind.HashSet
                or CollectionKind.Dictionary;
        }
    }
}

/// <param name="Optional">The type that can also hold no value.</param>
internal sealed record WrapperModel(
    INamedTypeSymbol Wrapper,
    INamedTypeSymbol? Optional,
    ITypeSymbol Value,
    bool HasCustomSentinel);

/// <param name="Value">The property type without <see cref="Nullable{T}"/>.</param>
/// <param name="IsKeyedList">Whether its items merge by their keys.</param>
internal sealed record PropertyModel(
    IPropertySymbol Symbol,
    ITypeSymbol Value,
    UnsetForm Unset,
    MergeShape Shape,
    bool IsKeyedList,
    CollectionModel? Collection,
    WrapperModel? Wrapper,
    IMethodSymbol? MergeMethod)
{
    public string Name => Symbol.EscapedName();
    public bool IsNullableStruct => Symbol.Type.TryGetNullableValue(out _);
}

/// <summary>Methods that replace generated parts of a type.</summary>
internal sealed record RoleMethods(
    IMethodSymbol? Merge,
    IMethodSymbol? Copy,
    IMethodSymbol? Empty,
    IMethodSymbol? Reset,
    IMethodSymbol? Validate);

/// <summary>A class whose properties generated code reads.</summary>
/// <param name="HasOperations">Whether its values merge, and aren't only built.</param>
/// <param name="Constructor">Creates an empty object. Null when a role method does it.</param>
internal sealed record LayeredTypeModel(
    INamedTypeSymbol Type,
    bool HasOperations,
    ImmutableArray<PropertyModel> Properties,
    RoleMethods Roles,
    IMethodSymbol? Constructor);

/// <summary>A type that gets a class with its operations.</summary>
/// <param name="Layered">Null when the values are only replaced, or something else merges them.</param>
/// <param name="Key">What generated code compares. Null without a key, or when a comparer is handwritten.</param>
internal sealed record OperationsModel(
    ITypeSymbol Type,
    LayeredTypeModel? Layered,
    KeyModel? Key);

/// <param name="Expression">Reads the part from the expression <c>x</c>.</param>
internal sealed record KeyPart(ITypeSymbol Type, string Expression);

internal sealed record KeyModel(INamedTypeSymbol Type, ImmutableArray<KeyPart> Parts);

internal enum MissingValue
{
    /// <summary>The property always has a value.</summary>
    Impossible,
    Error,
    StaysNull,
    UsesDefault,
}

/// <param name="Default">The expression for the value when no layer sets the property.</param>
/// <param name="ValidationAttributes">Expressions that create the attributes.</param>
internal sealed record BuiltPropertyModel(
    PropertyModel Source,
    MissingValue Missing,
    string? Default,
    ImmutableArray<string> ValidationAttributes);

/// <param name="FullName">The generated class.</param>
internal sealed record BuiltModel(
    LayeredTypeModel Source,
    string FullName,
    ImmutableArray<BuiltPropertyModel> Properties);

/// <param name="HandwrittenBuilt">What handwritten mappers make out of the config.</param>
internal sealed record ConfigModel(
    INamedTypeSymbol Type,
    string Key,
    ImmutableArray<HandwrittenBuiltModel> HandwrittenBuilt);

internal sealed record HandwrittenBuiltModel(INamedTypeSymbol Type, INamedTypeSymbol Mapper);

/// <summary>An implementation of one of the interfaces found in the project.</summary>
internal sealed record HandwrittenModel(INamedTypeSymbol Service, INamedTypeSymbol Implementation);

/// <summary>A class that creates the built form of a type.</summary>
internal sealed record MapperModel(ITypeSymbol Built, INamedTypeSymbol Mapper);

/// <param name="Mapper">Null for the one that this project generates.</param>
internal sealed record MapperReference(
    string BuiltName,
    bool IsVisibleOutside,
    INamedTypeSymbol? Mapper);

internal sealed record HierarchyMemberModel(INamedTypeSymbol Root, INamedTypeSymbol Type);

/// <param name="Name">What the generated members for the whole project are called after.</param>
/// <param name="Namespace">Where the classes go that only generated code uses.</param>
internal sealed record ModuleModel(
    Compilation Compilation,
    Features Features,
    LayeredTypes LayeredTypes,
    ModuleName Name,
    string Namespace,
    ImmutableArray<ConfigModel> Configs,
    ImmutableArray<OperationsModel> Operations,
    ImmutableArray<HierarchyMemberModel> HierarchyMembers,
    ImmutableArray<HandwrittenModel> Handwritten,
    ImmutableArray<BuiltModel> Built,
    ImmutableArray<JsonForm> JsonForms,
    ImmutableArray<DiagnosticInfo> Diagnostics);

/// <param name="RegistrationMethod">Adds the project to a service collection.</param>
/// <param name="Class">Lists what the project has, for code without a container.</param>
internal sealed record ModuleName(string RegistrationMethod, string Class);
