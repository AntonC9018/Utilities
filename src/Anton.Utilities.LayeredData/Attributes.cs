namespace Anton.Utilities.LayeredData;

/// <summary>
/// Marks a partial class as a config kept in layers. The generator adds its key, what merges and
/// copies it, its built class and its registration.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LayeredDataAttribute : Attribute
{
    /// <summary>The name in the serialized form. The class name when left out.</summary>
    public string? Key { get; init; }
}

/// <summary>
/// Marks a class whose layers merge property by property even when another project uses it.
/// Classes that a config of the same project uses need no mark.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LayeredPartAttribute : Attribute;

/// <summary>Gives a class inside a config a built class of its own, with its values checked.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class BuiltAttribute : Attribute;

/// <summary>
/// The value of a lower layer replaces the whole value of an upper one. Values are shared between
/// layers and never copied, so nothing may change them.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Property,
    Inherited = false)]
public sealed class ImmutableAttribute : Attribute;

/// <summary>
/// Marks an interface or abstract class whose implementations are found in every project that
/// registers its layered data. Layers with different implementations replace each other.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, Inherited = false)]
public sealed class OpenHierarchyAttribute : Attribute;

/// <summary>
/// Marks what tells list items apart: one or more properties, or a method that returns the key.
/// Items with equal keys merge.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, Inherited = false)]
public sealed class KeyAttribute : Attribute;

/// <summary>
/// Replaces the generated merge: <c>static T Merge(T from, T? into)</c> or
/// <c>T Merge(T? into)</c> on the value of the lower layer.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class MergeAttribute : Attribute;

/// <summary>Replaces the generated copy: <c>static T Copy(T from)</c> or <c>T Copy()</c>.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class CopyAttribute : Attribute;

/// <summary>Replaces the generated empty value: <c>static T Empty()</c>.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class EmptyAttribute : Attribute;

/// <summary>
/// Replaces the generated reset: <c>static T Reset(T item)</c>, <c>T Reset()</c> or
/// <c>void Reset()</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class ResetAttribute : Attribute;

/// <summary>
/// Checks the built class: <c>static void Validate(TBuilt built)</c>, which throws, or
/// <c>static IEnumerable&lt;string&gt; Validate(TBuilt built)</c>, which returns the problems.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class ValidateAttribute : Attribute;

/// <summary>
/// Names the method that merges this property:
/// <c>static TProperty Merge(TProperty from, TProperty into)</c>. It runs only when the lower layer
/// sets the property.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class MergeMethodAttribute(string methodName) : Attribute
{
    public string MethodName { get; } = methodName;
}

/// <summary>Lets the property stay without a value in the built class.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class OptionalAttribute : Attribute;

/// <summary>The value of the property in the built class when no layer sets it.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class DefaultAttribute(object value) : Attribute
{
    public object Value { get; } = value;
}

/// <summary>
/// Names the static method without parameters that returns the value of the property in the built
/// class when no layer sets it.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class DefaultMethodAttribute(string methodName) : Attribute
{
    public string MethodName { get; } = methodName;
}

/// <summary>
/// Names the generated registration method: <c>[assembly: LayeredDataModule("Lessons")]</c> makes
/// it <c>AddLessons()</c>. Without it the name comes from the last part of the assembly name.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class LayeredDataModuleAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>
/// Written by the generator: which method registers the layered data of this assembly, and for which
/// types, so that the generators of other projects can use them.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class LayeredDataRegistrationAttribute(string methodName, params Type[] types) : Attribute
{
    public string MethodName { get; } = methodName;
    public Type[] Types { get; } = types;

    /// <summary>What the assembly has a handwritten <see cref="IMerger{T}"/> for.</summary>
    public Type[] Mergers { get; init; } = [];

    /// <summary>What the assembly has a handwritten <see cref="IBasicOperations{T}"/> for.</summary>
    public Type[] Operations { get; init; } = [];

    /// <summary>What the assembly has a handwritten <see cref="IKeyEqualityComparer{T}"/> for.</summary>
    public Type[] KeyComparers { get; init; } = [];

    /// <summary>
    /// The classes that handwritten mappers read, each followed by the one it creates.
    /// </summary>
    public Type[] Mapped { get; init; } = [];
}
