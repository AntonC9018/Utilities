using System.Collections.Immutable;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Anton.Utilities.Building;

/// <summary>Collects what is wrong with one built class.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct BuiltValidator(Type type)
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
            throw new InvalidValuesException(type: type, failures: _failures.ToImmutable());
        }
    }
}
