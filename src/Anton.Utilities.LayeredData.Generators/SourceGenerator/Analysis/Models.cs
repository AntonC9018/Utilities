using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SourceGeneration.Models;

namespace Anton.Utilities.LayeredData.Generators.Analysis;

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

    /// <summary>The registered operations of its type merge it.</summary>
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
/// <param name="CopiesWithOperations">Whether the registered operations of the type copy it.</param>
/// <param name="IsKeyedList">Whether its items merge by their keys.</param>
internal sealed record PropertyModel(
    IPropertySymbol Symbol,
    ITypeSymbol Value,
    UnsetForm Unset,
    MergeShape Shape,
    bool CopiesWithOperations,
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

/// <param name="IsHandwritten">Whether the project implements all operations of the type itself.</param>
/// <param name="Constructor">Creates an empty object. Null when a role method does it.</param>
internal sealed record LayeredTypeModel(
    INamedTypeSymbol Type,
    bool IsHandwritten,
    ImmutableArray<PropertyModel> Properties,
    RoleMethods Roles,
    IMethodSymbol? Constructor);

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

/// <param name="HandwrittenBuilt">Classes that handwritten mappers make out of the config.</param>
internal sealed record ConfigModel(
    INamedTypeSymbol Type,
    string Key,
    ImmutableArray<INamedTypeSymbol> HandwrittenBuilt);

/// <summary>An implementation of a layered data interface found in the project.</summary>
internal sealed record HandwrittenModel(INamedTypeSymbol Service, INamedTypeSymbol Implementation);

internal sealed record HierarchyMemberModel(INamedTypeSymbol Root, INamedTypeSymbol Type);

internal sealed record ModuleModel(
    Compilation Compilation,
    LayeredTypes LayeredTypes,
    string RegistrationMethod,
    string Namespace,
    ImmutableArray<ConfigModel> Configs,
    ImmutableArray<LayeredTypeModel> Types,
    ImmutableArray<ITypeSymbol> ImmutableTypes,
    ImmutableArray<KeyModel> Keys,
    ImmutableArray<ITypeSymbol> KeyedListItems,
    ImmutableArray<INamedTypeSymbol> HierarchyRoots,
    ImmutableArray<HierarchyMemberModel> HierarchyMembers,
    ImmutableArray<HandwrittenModel> Handwritten,
    ImmutableArray<BuiltModel> Built,
    ImmutableArray<JsonForm> JsonForms,
    ImmutableArray<DiagnosticInfo> Diagnostics);
