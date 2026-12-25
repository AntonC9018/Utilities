using Anton.Utilities.Generators.Analysis;
using Microsoft.CodeAnalysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Writes the members of <c>IKeyEqualityComparer</c>.</summary>
internal static class KeyEmitter
{
    public static void WriteGenerated(IndentedTextWriter writer, KeyModel key)
    {
        string type = key.Type.FullName();
        writer.WriteLine();
        writer.WriteLine($"public bool Equals({type}? x, {type}? y)");
        using (writer.WriteBlock())
        {
            writer.WriteLine("if (x is null || y is null)");
            using (writer.WriteBlock())
            {
                writer.WriteLine("return x is null && y is null;");
            }

            var equalities = key.Parts.Select((x, i) => $"{Comparer(x)}.Equals(KeyPart{i}(x), KeyPart{i}(y))");
            string condition = string.Join(separator: "\n    && ", equalities);
            writer.WriteLine($"return {condition};", isMultiline: true);
        }

        writer.WriteLine();
        writer.WriteLine($"public int GetHashCode({type} x)");
        using (writer.WriteBlock())
        {
            writer.WriteLine("var ret = new global::System.HashCode();");
            for (int i = 0; i < key.Parts.Length; i++)
            {
                writer.WriteLine($"ret.Add(KeyPart{i}(x));");
            }
            writer.WriteLine("return ret.ToHashCode();");
        }

        // Messages have to read the same everywhere.
        var texts = key.Parts.Select((_, i) => $"{{KeyPart{i}(item)}}");
        string text = string.Join(separator: ", ", texts);
        writer.WriteLine();
        writer.WriteLine($"public string KeyText({type} item)");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"return string.Create(global::System.Globalization.CultureInfo.InvariantCulture, $\"{text}\");");
        }

        for (int i = 0; i < key.Parts.Length; i++)
        {
            var part = key.Parts[i];
            writer.WriteLine();
            writer.WriteLine($"private static {part.Type.DeclaredName()} KeyPart{i}({type} x) => {part.Expression};");
        }
    }

    /// <param name="comparer">The object that does the work.</param>
    public static void WriteForwarded(
        IndentedTextWriter writer,
        ITypeSymbol type,
        string comparer)
    {
        string name = type.FullName();
        string nullable = type.IsValueType ? "" : "?";
        writer.WriteLine();
        writer.WriteLine($"public bool Equals({name}{nullable} x, {name}{nullable} y) => {comparer}.Equals(x, y);");
        writer.WriteLine();
        writer.WriteLine($"public int GetHashCode({name} x) => {comparer}.GetHashCode(x);");
        writer.WriteLine();
        writer.WriteLine($"public string KeyText({name} item) => {comparer}.KeyText(item);");
    }

    private static string Comparer(KeyPart part)
    {
        return $"global::System.Collections.Generic.EqualityComparer<{part.Type.DeclaredName()}>.Default";
    }
}
