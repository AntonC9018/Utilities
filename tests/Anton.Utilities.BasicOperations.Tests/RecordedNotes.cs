namespace Anton.Utilities.BasicOperations.Tests;

/// <summary>Writes every note down as text.</summary>
internal sealed class RecordedNotes : INotes
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines => _lines;
    public OperationContext Context => new(this);

    public void Set<T>(
        PropertyPath path,
        T? old,
        T? value)
    {
        _lines.Add($"{path}: {Text(old)} to {Text(value)}");
    }

    public void Reset<T>(PropertyPath path, T? old) => _lines.Add($"{path}: reset {Text(old)}");
    public void Added<T>(PropertyPath path, T item) => _lines.Add($"{path}: added");
    public void Removed<T>(PropertyPath path, T item) => _lines.Add($"{path}: removed");

    public void Cleared<T>(PropertyPath path, IReadOnlyList<T>? old)
    {
        int count = old?.Count ?? 0;
        _lines.Add($"{path}: cleared {count}");
    }

    public void Merged(PropertyPath path) => _lines.Add($"{path}: merged");

    private static string Text<T>(T? value) => value?.ToString() ?? "nothing";
}
