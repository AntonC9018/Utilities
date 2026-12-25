using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators.Analysis;

/// <summary>How a type is serialized.</summary>
internal abstract record JsonForm(ITypeSymbol Type);

/// <summary>Only a converter added to the options can serialize it.</summary>
internal sealed record JsonOptionsForm(ITypeSymbol Type) : JsonForm(Type);

/// <param name="Converter">The property of <c>JsonMetadataServices</c>.</param>
internal sealed record JsonScalarForm(ITypeSymbol Type, string Converter) : JsonForm(Type);

internal sealed record JsonEnumForm(ITypeSymbol Type) : JsonForm(Type);

internal sealed record JsonNullableForm(ITypeSymbol Type, ITypeSymbol Value) : JsonForm(Type);

internal sealed record JsonWrapperForm(ITypeSymbol Type, WrapperModel Wrapper) : JsonForm(Type);

internal sealed record JsonCollectionForm(ITypeSymbol Type, CollectionModel Collection) : JsonForm(Type);

internal sealed record JsonConverterForm(ITypeSymbol Type, INamedTypeSymbol Converter) : JsonForm(Type);

/// <param name="Constructor">Null when values can only be written.</param>
internal sealed record JsonObjectForm(
    ITypeSymbol Type,
    IMethodSymbol? Constructor,
    ImmutableArray<JsonPropertyModel> Properties) : JsonForm(Type);

/// <param name="Parameter">The constructor parameter that takes the value.</param>
/// <param name="IsSet">False when the constructor takes the value.</param>
/// <param name="Unset">How a layer leaves it unset. Null outside of layered types.</param>
/// <param name="Collection">Null when the property doesn't hold a collection.</param>
/// <param name="IgnoreCondition">A member of <c>JsonIgnoreCondition</c>.</param>
internal sealed record JsonPropertyModel(
    IPropertySymbol Symbol,
    IParameterSymbol? Parameter,
    bool IsSet,
    bool IsRequired,
    UnsetForm? Unset,
    CollectionModel? Collection,
    string? SerializedName,
    int? Order,
    string? IgnoreCondition,
    INamedTypeSymbol? Converter);
