using Microsoft.CodeAnalysis;

namespace Anton.Utilities.Generators;

internal static class Diagnostics
{
    public static readonly DiagnosticDescriptor NotPartial = Error(
        id: "AUL0001",
        title: "Type must be partial",
        message: "'{0}' and the types around it must be partial, so that generated code can be added to it");

    public static readonly DiagnosticDescriptor UnsupportedType = Error(
        id: "AUL0002",
        title: "Unsupported type",
        message: "'{0}' isn't supported: {1}");

    public static readonly DiagnosticDescriptor NoUnsetValue = Error(
        id: "AUL0003",
        title: "Property can't be left unset",
        message: "'{0}' always has a value, so a layer can't leave it unset; make it {1}");

    public static readonly DiagnosticDescriptor ItemsWithoutKey = Error(
        id: "AUL0004",
        title: "List items have no key",
        message: "Items of '{0}' can't be matched between layers; put [Key] on what tells '{1}' items apart, or [Immutable] on the property or the item class to replace the whole list");

    public static readonly DiagnosticDescriptor UnsupportedCollection = Error(
        id: "AUL0005",
        title: "Unsupported collection",
        message: "'{0}' can't be merged: {1}; or put [Immutable] on the property to replace it whole and share it between layers");

    public static readonly DiagnosticDescriptor NotSettable = Error(
        id: "AUL0006",
        title: "Member can't be merged",
        message: "'{0}' can't be merged: {1}");

    public static readonly DiagnosticDescriptor DuplicateRole = Error(
        id: "AUL0007",
        title: "Several implementations of one part",
        message: "'{0}' has more than one {1}");

    public static readonly DiagnosticDescriptor RoleSignature = Warning(
        id: "AUL0008",
        title: "Method signature doesn't fit its role",
        message: "'{0}' is ignored, because its signature doesn't fit; expected {1}");

    public static readonly DiagnosticDescriptor RoleNotAccessible = Error(
        id: "AUL0009",
        title: "Member isn't accessible",
        message: "'{0}' must be public or internal, because generated code uses it");

    public static readonly DiagnosticDescriptor NoConstructor = Error(
        id: "AUL0010",
        title: "Type can't be created",
        message: "'{0}' needs a constructor without parameters, a static method with [Empty], or [Immutable] when it never changes");

    public static readonly DiagnosticDescriptor AbstractValue = Error(
        id: "AUL0011",
        title: "Abstract type isn't an open hierarchy",
        message: "'{0}' can hold different types; put [OpenHierarchy] on '{1}' to merge them, or [Immutable] on the property or the type to replace them");

    public static readonly DiagnosticDescriptor StartsWithValue = Warning(
        id: "AUL0012",
        title: "Property starts with a value",
        message: "'{0}' starts with a value, so every layer sets it and hides the layers above; use [Default] for the final value");

    public static readonly DiagnosticDescriptor OptionalNeedsStartingValue = Warning(
        id: "AUL0013",
        title: "Optional wrapper starts with a value",
        message: "'{0}' isn't null by default, because '{1}' has its own null sentinel; start it with '{1}.Null'");

    public static readonly DiagnosticDescriptor StartsNull = Error(
        id: "AUL0014",
        title: "Property hides that it starts null",
        message: "'{0}' starts null although its type says it can't; make it nullable or required");

    public static readonly DiagnosticDescriptor DefaultOnSetProperty = Error(
        id: "AUL0015",
        title: "Property needs no default",
        message: "'{0}' has {1}, but {2}");

    public static readonly DiagnosticDescriptor DefaultConversion = Error(
        id: "AUL0016",
        title: "Default value has the wrong type",
        message: "The [Default] of '{0}' can't be converted to '{1}'; use [DefaultMethod]");

    public static readonly DiagnosticDescriptor NamedMethod = Error(
        id: "AUL0017",
        title: "Named method doesn't fit",
        message: "'{0}' names '{1}', which must be {2}");

    public static readonly DiagnosticDescriptor RoleHasNoEffect = Warning(
        id: "AUL0018",
        title: "Member has no effect",
        message: "'{0}' has no effect: {1}");

    public static readonly DiagnosticDescriptor ValidationAttribute = Error(
        id: "AUL0019",
        title: "Unsupported validation attribute",
        message: "[{0}] on '{1}' can't be checked without reflection; use a [Validate] method");

    public static readonly DiagnosticDescriptor JsonAttribute = Error(
        id: "AUL0020",
        title: "Unsupported JSON attribute",
        message: "[{0}] on '{1}' isn't supported by the generated serialization, or names a converter that generated code can't create");

    public static readonly DiagnosticDescriptor HierarchyMember = Error(
        id: "AUL0021",
        title: "Unsupported open hierarchy type",
        message: "'{0}' can't be part of the open hierarchy '{1}': {2}");

    public static readonly DiagnosticDescriptor HandwrittenNotUsable = Warning(
        id: "AUL0022",
        title: "Implementation isn't used",
        message: "'{0}' isn't used, because {1}");

    public static readonly DiagnosticDescriptor HandwrittenDuplicate = Error(
        id: "AUL0023",
        title: "Several implementations of one interface",
        message: "'{0}' and '{1}' both implement '{2}'");

    public static readonly DiagnosticDescriptor ModuleName = Error(
        id: "AUL0024",
        title: "Invalid registration method name",
        message: "'{0}' can't be a part of a method name");

    public static readonly DiagnosticDescriptor DuplicateName = Error(
        id: "AUL0025",
        title: "Several types with one serialized name",
        message: "'{0}' and '{1}' are both saved as '{2}'; rename one of them");

    public static readonly DiagnosticDescriptor NotReadable = Warning(
        id: "AUL0026",
        title: "Saved values can't be read back",
        message: "'{0}' can't be read back after it is saved: {1}");

    public static readonly DiagnosticDescriptor OperationsMissing = Error(
        id: "AUL0027",
        title: "Type of another project has no operations",
        message: "'{0}' can't be merged: put [GenerateOperations] on '{1}' in its project, or [Immutable] on the property to replace it");

    public static readonly DiagnosticDescriptor NameTaken = Error(
        id: "AUL0028",
        title: "Name of a generated class is taken",
        message: "'{0}' has the name of the class that is generated for '{1}'; rename it");

    public static readonly DiagnosticDescriptor HiddenSetter = Warning(
        id: "AUL0029",
        title: "Property has no visible setter",
        message: "'{0}' doesn't take part, because this project can't see a setter; add a public 'set' or 'init', or suppress this if the property is computed");

    private static DiagnosticDescriptor Error(
        string id,
        string title,
        string message)
    {
        return Create(
            id: id,
            title: title,
            message: message,
            severity: DiagnosticSeverity.Error);
    }

    private static DiagnosticDescriptor Warning(
        string id,
        string title,
        string message)
    {
        return Create(
            id: id,
            title: title,
            message: message,
            severity: DiagnosticSeverity.Warning);
    }

    private static DiagnosticDescriptor Create(
        string id,
        string title,
        string message,
        DiagnosticSeverity severity)
    {
        return new(
            id: id,
            title: title,
            messageFormat: message,
            category: "Anton.Utilities",
            defaultSeverity: severity,
            isEnabledByDefault: true);
    }
}
