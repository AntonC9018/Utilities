namespace Anton.Utilities.Generators;

/// <summary>Metadata names of the types that the generator reads.</summary>
public static class RuntimeNames
{
    public const string OperationsNamespace = "Anton.Utilities.BasicOperations";
    public const string GenerateOperations = OperationsNamespace + ".GenerateOperationsAttribute";
    public const string Immutable = OperationsNamespace + ".ImmutableAttribute";
    public const string OpenHierarchy = OperationsNamespace + ".OpenHierarchyAttribute";
    public const string Key = OperationsNamespace + ".KeyAttribute";
    public const string Merge = OperationsNamespace + ".MergeAttribute";
    public const string Copy = OperationsNamespace + ".CopyAttribute";
    public const string Empty = OperationsNamespace + ".EmptyAttribute";
    public const string Reset = OperationsNamespace + ".ResetAttribute";
    public const string MergeMethod = OperationsNamespace + ".MergeMethodAttribute";
    public const string GeneratedOperations = OperationsNamespace + ".GeneratedOperationsAttribute";
    public const string Merger = OperationsNamespace + ".IMerger`1";
    public const string BasicOperations = OperationsNamespace + ".IBasicOperations`1";
    public const string KeyComparer = OperationsNamespace + ".IKeyEqualityComparer`1";
    public const string ObjectOperations = OperationsNamespace + ".IObjectOperations`1";
    public const string OperationContext = OperationsNamespace + ".OperationContext";

    public const string BuildingNamespace = "Anton.Utilities.Building";
    public const string Built = BuildingNamespace + ".BuiltAttribute";
    public const string Validate = BuildingNamespace + ".ValidateAttribute";
    public const string Optional = BuildingNamespace + ".OptionalAttribute";
    public const string Default = BuildingNamespace + ".DefaultAttribute";
    public const string DefaultMethod = BuildingNamespace + ".DefaultMethodAttribute";
    public const string GeneratedMapper = BuildingNamespace + ".GeneratedMapperAttribute";
    public const string DataMapper = BuildingNamespace + ".IDataMapper`2";

    public const string LayersNamespace = "Anton.Utilities.Layers";
    public const string LayeredData = LayersNamespace + ".LayeredDataAttribute";
    public const string Module = LayersNamespace + ".LayeredDataModuleAttribute";
    public const string NodeDataKey = LayersNamespace + ".NodeDataKey`1";

    public const string ScopedConfigsNamespace = "Anton.Utilities.ScopedConfigs";
    public const string LayeredDataInterface = ScopedConfigsNamespace + ".ILayeredData`1";

    public const string LayersJsonNamespace = "Anton.Utilities.Layers.Json";
    public const string LayeredJsonModule = LayersJsonNamespace + ".LayeredJsonModule";

    public const string Wrapper = "Anton.Utilities.Wrappers.WrapperAttribute";
    public const string ServiceCollection = "Microsoft.Extensions.DependencyInjection.IServiceCollection";
    public const string ValidationAttribute = "System.ComponentModel.DataAnnotations.ValidationAttribute";
    public const string LayerNameProperty = "$LayerName";
    public const string JsonNamespace = "System.Text.Json.Serialization";
}
