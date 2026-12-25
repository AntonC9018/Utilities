using Anton.Utilities.Generators.Analysis;
using SourceGeneration.Helpers;

namespace Anton.Utilities.Generators.Emission;

/// <summary>
/// Writes what adds the types of the project to their hierarchies. It runs before any other code
/// of the project, so no value of such a type can exist earlier.
/// </summary>
internal static class HierarchyEmitter
{
    /// <summary>Returns null when the project has no such types.</summary>
    public static string? Emit(EmissionContext context)
    {
        var members = context.Module.HierarchyMembers;
        if (members.IsEmpty)
        {
            return null;
        }

        using var writer = context.StartFile();
        writer.WriteLine();
        writer.WriteLine("internal static class HierarchyMembers");
        using (writer.WriteBlock())
        {
            writer.WriteLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
            writer.WriteLine("internal static void Add()");
            using (writer.WriteBlock())
            {
                foreach (var member in members)
                {
                    writer.WriteLine(Call(context: context, member: member));
                }
            }
        }
        return writer.ToString();
    }

    private static string Call(EmissionContext context, HierarchyMemberModel member)
    {
        const string runtime = EmissionContext.Operations;
        string type = member.Type.FullName();
        string operations = $"{runtime}.ImmutableOperations<{type}>.Instance";
        string comparer = "null";
        bool hasOperations = context.OperationsClass(member.Type) is not null;
        if (hasOperations)
        {
            operations = context.OperationsInstance(member.Type);
        }
        if (hasOperations && context.HasKey(member.Type))
        {
            comparer = operations;
        }
        return $"{runtime}.OpenHierarchyOperations<{member.Root.FullName()}>.Instance.Add<{type}>({operations}, {operations}, {comparer});";
    }
}
