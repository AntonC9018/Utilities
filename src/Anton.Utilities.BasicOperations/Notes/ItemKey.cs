using System.Globalization;

namespace Anton.Utilities.BasicOperations;

/// <summary>
/// What tells an item of a list apart from the others. It is taken out of the item, so changing the
/// item later doesn't change it.
/// </summary>
public abstract class ItemKey : IEquatable<ItemKey>
{
    private ItemKey()
    {
    }

    /// <param name="value">A value that never changes. Its text is what paths show.</param>
    /// <param name="comparer">Decides which keys are the same. Null uses the default one.</param>
    public static ItemKey Of<T>(T value, IEqualityComparer<T>? comparer = null)
    {
        return new Typed<T>(value: value, comparer: comparer ?? EqualityComparer<T>.Default);
    }

    public abstract bool Equals(ItemKey? other);
    public sealed override bool Equals(object? obj) => Equals(obj as ItemKey);
    public abstract override int GetHashCode();
    public abstract override string ToString();

    private sealed class Typed<T>(T value, IEqualityComparer<T> comparer) : ItemKey
    {
        private readonly T _value = value;

        public override bool Equals(ItemKey? other)
        {
            return other is Typed<T> typed && comparer.Equals(x: typed._value, y: _value);
        }

        public override int GetHashCode() => _value is null ? 0 : comparer.GetHashCode(_value);

        // Paths have to read the same everywhere.
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{_value}");
    }
}
