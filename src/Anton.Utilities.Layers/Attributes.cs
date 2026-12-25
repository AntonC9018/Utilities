namespace Anton.Utilities.Layers;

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
/// Names the generated registration method: <c>[assembly: LayeredDataModule("Lessons")]</c> makes
/// it <c>AddLessons()</c>. Without it the name comes from the last part of the assembly name.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class LayeredDataModuleAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
