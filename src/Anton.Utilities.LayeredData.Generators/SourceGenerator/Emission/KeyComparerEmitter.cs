using Anton.Utilities.LayeredData.Generators.Analysis;

namespace Anton.Utilities.LayeredData.Generators.Emission;

internal static class KeyComparerEmitter
{
    public static string Emit(EmissionContext context, KeyModel key)
    {
        string type = key.Type.FullName();
        string name = context.KeyComparerName(key.Type);
        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine($"internal sealed class {name} : {EmissionContext.Runtime}.IKeyEqualityComparer<{type}>");
        using (writer.WriteBlock())
        {
            writer.WriteLine($"public bool Equals({type}? x, {type}? y)");
            using (writer.WriteBlock())
            {
                writer.WriteLine("if (x is null || y is null)");
                using (writer.WriteBlock())
                {
                    writer.WriteLine("return x is null && y is null;");
                }

                var equalities = key.Parts.Select((x, i) => $"{Comparer(x)}.Equals(Part{i}(x), Part{i}(y))");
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
                    writer.WriteLine($"ret.Add(Part{i}(x));");
                }
                writer.WriteLine("return ret.ToHashCode();");
            }

            for (int i = 0; i < key.Parts.Length; i++)
            {
                var part = key.Parts[i];
                writer.WriteLine();
                writer.WriteLine($"private static {part.Type.DeclaredName()} Part{i}({type} x) => {part.Expression};");
            }
        }
        return writer.ToString();
    }

    private static string Comparer(KeyPart part)
    {
        return $"global::System.Collections.Generic.EqualityComparer<{part.Type.DeclaredName()}>.Default";
    }
}
