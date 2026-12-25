namespace Anton.Utilities.Layers;

/// <summary>What a layer is called in messages and in its serialized form.</summary>
public readonly record struct Layer(string Value) : ICreateFromString<Layer>
{
    public static readonly NameRegistry<Layer> Registry = new();
    public static readonly Layer DefaultLayer = Registry.Register("Default");
    public static Layer Unnamed => new("");
    public static Layer Create(string v) => new(v);
    public override string ToString() => Value;
}
