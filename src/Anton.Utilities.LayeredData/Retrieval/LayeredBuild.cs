using System.Collections.Immutable;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Anton.Utilities.LayeredData;

/// <summary>What generated mappers are made of. Not meant to be called by hand.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LayeredBuild
{
    public static IReadOnlyList<TTo> Items<TFrom, TTo>(
        IEnumerable<TFrom> items,
        IDataMapper<TFrom, TTo> mapper)
    {
        return items.Select(mapper.Map).ToArray();
    }

    /// <summary>An immutable array that nobody created has no items, but fails when it is read.</summary>
    public static ImmutableArray<T> Created<T>(ImmutableArray<T> items) => items.IsDefault ? [] : items;

    public static IReadOnlyDictionary<TKey, TTo> Values<TKey, TFrom, TTo>(
        IEnumerable<KeyValuePair<TKey, TFrom>> items,
        IEqualityComparer<TKey>? keyComparer,
        IDataMapper<TFrom, TTo> mapper)
        where TKey : notnull
    {
        return items.ToDictionary(
            keySelector: x => x.Key,
            elementSelector: x => mapper.Map(x.Value),
            comparer: keyComparer);
    }
}

/// <summary>Collects what is wrong with one built class.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct LayeredValidator(Type configType)
{
    private readonly ImmutableArray<string>.Builder _failures = ImmutableArray.CreateBuilder<string>();

    public void Check(
        ValidationAttribute attribute,
        object built,
        object? value,
        string propertyName)
    {
        var context = new ValidationContext(
            instance: built,
            displayName: propertyName,
            serviceProvider: null,
            items: null)
        {
            MemberName = propertyName,
        };
        var result = attribute.GetValidationResult(value: value, validationContext: context);
        if (result != ValidationResult.Success)
        {
            _failures.Add(result!.ErrorMessage ?? $"The field {propertyName} is invalid.");
        }
    }

    public void AddFailures(IEnumerable<string> failures) => _failures.AddRange(failures);

    public void ThrowIfInvalid()
    {
        if (_failures.Count > 0)
        {
            throw new LayeredDataValidationException(
                configType: configType,
                failures: _failures.ToImmutable());
        }
    }
}
