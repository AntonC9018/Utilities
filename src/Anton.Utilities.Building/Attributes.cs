using System.ComponentModel;

namespace Anton.Utilities.Building;

/// <summary>
/// Writes a second class with the final values, where nothing is missing by accident, and what
/// creates it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class BuiltAttribute : Attribute;

/// <summary>
/// Checks the built class: <c>static void Validate(TBuilt built)</c>, which throws, or
/// <c>static IEnumerable&lt;string&gt; Validate(TBuilt built)</c>, which returns the problems.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class ValidateAttribute : Attribute;

/// <summary>Lets the property stay without a value in the built class.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class OptionalAttribute : Attribute;

/// <summary>The value of the property in the built class when nothing sets it.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class DefaultAttribute(object value) : Attribute
{
    public object Value { get; } = value;
}

/// <summary>
/// Names the static method without parameters that returns the value of the property in the built
/// class when nothing sets it.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class DefaultMethodAttribute(string methodName) : Attribute
{
    public string MethodName { get; } = methodName;
}

/// <summary>
/// Written by the generator: the class that creates <paramref name="built"/> out of
/// <paramref name="source"/>, so that the generators of other projects can use it.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GeneratedMapperAttribute(
    Type source,
    Type built,
    Type mapper)
    : Attribute
{
    public Type Source { get; } = source;
    public Type Built { get; } = built;
    public Type Mapper { get; } = mapper;
}
