namespace Anton.Utilities.LayeredData.Generators;

/// <summary>Metadata names of the runtime types that the generator reads.</summary>
public static class LayeredDataNames
{
    public const string Namespace = "Anton.Utilities.LayeredData";

    public const string LayeredData = Namespace + ".LayeredDataAttribute";
    public const string LayeredPart = Namespace + ".LayeredPartAttribute";
    public const string Built = Namespace + ".BuiltAttribute";
    public const string Immutable = Namespace + ".ImmutableAttribute";
    public const string OpenHierarchy = Namespace + ".OpenHierarchyAttribute";
    public const string Key = Namespace + ".KeyAttribute";
    public const string Merge = Namespace + ".MergeAttribute";
    public const string Copy = Namespace + ".CopyAttribute";
    public const string Empty = Namespace + ".EmptyAttribute";
    public const string Reset = Namespace + ".ResetAttribute";
    public const string Validate = Namespace + ".ValidateAttribute";
    public const string MergeMethod = Namespace + ".MergeMethodAttribute";
    public const string Optional = Namespace + ".OptionalAttribute";
    public const string Default = Namespace + ".DefaultAttribute";
    public const string DefaultMethod = Namespace + ".DefaultMethodAttribute";
    public const string Module = Namespace + ".LayeredDataModuleAttribute";
    public const string Registration = Namespace + ".LayeredDataRegistrationAttribute";

    public const string Merger = Namespace + ".IMerger`1";
    public const string BasicOperations = Namespace + ".IBasicOperations`1";
    public const string KeyComparer = Namespace + ".IKeyEqualityComparer`1";
    public const string DataMapper = Namespace + ".IDataMapper`2";
    public const string NodeDataKey = Namespace + ".NodeDataKey`1";
    public const string LayeredDataInterface = Namespace + ".ILayeredData";

    public const string Wrapper = "Anton.Utilities.Wrappers.WrapperAttribute";
    public const string ValidationAttribute = "System.ComponentModel.DataAnnotations.ValidationAttribute";
    public const string JsonNamespace = "System.Text.Json.Serialization";
}
