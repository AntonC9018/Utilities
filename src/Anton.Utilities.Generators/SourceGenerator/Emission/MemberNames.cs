using Microsoft.CodeAnalysis.CSharp;

namespace Anton.Utilities.Generators.Emission;

/// <summary>Gives the members of a generated class names that differ from each other and from the class.</summary>
internal sealed class MemberNames(string className)
{
    private readonly HashSet<string> _used = new(StringComparer.Ordinal)
    {
        className,
    };

    /// <summary>The first member that asks for a name gets it.</summary>
    public string Unique(string name)
    {
        string ret = name;
        for (int i = 2; !_used.Add(ret); i++)
        {
            ret = $"{name}_{i}";
        }

        bool isKeyword = SyntaxFacts.GetKeywordKind(ret) != SyntaxKind.None;
        if (isKeyword)
        {
            return $"@{ret}";
        }
        return ret;
    }
}
