namespace Anton.Utilities.Building;

/// <summary>Makes the built class out of an object whose values can be missing.</summary>
public interface IDataMapper<in TFrom, out TTo>
{
    TTo Map(TFrom input);
}
