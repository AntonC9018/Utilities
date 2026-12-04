using System.Globalization;
using Anton.Utilities.Wrappers;

namespace Anton.Utilities.Wrappers.Usage.Tests;

public sealed class WrapperUsageTests
{
    [Fact]
    public void Wrapper_supports_explicit_casts_and_formatting()
    {
        var specialty = new Specialty("editor");
        string value = (string) specialty;
        Specialty roundTrip = (Specialty) value;

        Assert.Equal(expected: "editor", actual: specialty.ToString());
        Assert.Equal(expected: "editor", actual: value);
        Assert.Equal(expected: specialty, actual: roundTrip);

        var language = new Language(42);
        Assert.Equal(expected: "42", actual: language.ToString());
        var formatted = language.TryFormat(
            destination: new char[4],
            charsWritten: out var written,
            format: default,
            provider: CultureInfo.InvariantCulture);
        Assert.True(condition: formatted);
        Assert.Equal(expected: 2, actual: written);
    }

    [Fact]
    public void Optional_wrapper_tracks_sentinels_and_value()
    {
        OptionalLanguage missing = default;
        Assert.False(condition: missing.HasValue);
        Assert.Equal(expected: OptionalLanguage.Null, actual: missing);
        var missingHasValue = missing.TryGetValue(out _);
        Assert.False(condition: missingHasValue);

        OptionalLanguage present = new Language(7);
        Assert.True(condition: present.HasValue);
        var expectedLanguage = new Language(7);
        Assert.Equal(expected: expectedLanguage, actual: present.ValueOrThrow);
        var presentHasValue = present.TryGetValue(out var language);
        Assert.True(condition: presentHasValue);
        Assert.Equal(expected: expectedLanguage, actual: language);

        OptionalPositive negativeSentinel = default;
        Assert.True(condition: negativeSentinel.HasValue);
        Assert.False(condition: OptionalPositive.Null.HasValue);
        Assert.Equal(expected: "", actual: OptionalPositive.Null.ToString());
    }
}

[Wrapper]
public readonly partial record struct Specialty(string Value);

[Wrapper(OptionalType = typeof(OptionalLanguage))]
public readonly partial record struct Language(ushort Value);

public readonly partial record struct OptionalLanguage;

[Wrapper(OptionalType = typeof(OptionalPositive), NullSentinelMember = nameof(NullSentinel))]
public readonly partial record struct Positive(int Value)
{
    internal const int NullSentinel = -1;
}

public readonly partial record struct OptionalPositive;
