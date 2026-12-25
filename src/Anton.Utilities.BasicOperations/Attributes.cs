using System.ComponentModel;

namespace Anton.Utilities.BasicOperations;

/// <summary>
/// Writes the operations, property names and editor of a class. Classes that such a class of the
/// same project uses get their operations without it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GenerateOperationsAttribute : Attribute;

/// <summary>
/// Merging replaces the whole value. Values are shared and never copied, so nothing may change them.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Property,
    Inherited = false)]
public sealed class ImmutableAttribute : Attribute;

/// <summary>
/// Marks an interface or abstract class whose implementations are found in every project that uses
/// the generator. Values of different types replace each other, and of the same type merge.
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
/// <c>T Merge(T? into)</c> on the value that is applied. Both can take an
/// <see cref="OperationContext"/> at the end, to note what they change.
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
/// Names the method that merges this property:
/// <c>static TProperty Merge(TProperty from, TProperty into)</c>. It runs only when the value that
/// is applied sets the property. It can take an <see cref="OperationContext"/> at the end, to note
/// what it changes.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class MergeMethodAttribute(string methodName) : Attribute
{
    public string MethodName { get; } = methodName;
}

/// <summary>
/// Written by the generator: the class with the operations of a type, so that the generators of
/// other projects can use it.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GeneratedOperationsAttribute(Type type, Type operations) : Attribute
{
    public Type Type { get; } = type;
    public Type Operations { get; } = operations;

    /// <summary>Whether the operations also compare items by their key.</summary>
    public bool HasKey { get; init; }
}
