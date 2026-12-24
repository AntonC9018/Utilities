namespace Anton.Utilities.LayeredData.Generators;

/// <summary>A new kind of model was added without the code that emits it.</summary>
internal sealed class UnexpectedModelException(object model)
    : InvalidOperationException($"Nothing emits {model}")
{
    public object Model { get; } = model;
}
