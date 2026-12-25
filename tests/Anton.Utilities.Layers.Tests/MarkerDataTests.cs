using Anton.Utilities.Layers.Tests.Sample;
using Anton.Utilities.ScopedConfigs;
using Anton.Utilities.Trees;

namespace Anton.Utilities.Layers.Tests;

public sealed class MarkerDataTests
{
    private sealed class TestMarkerDataHelper : MarkerDataHelperBase<MarkerConfig>
    {
        public override MarkerConfig GetMarkerData(IServiceProvider sp) => throw new NotSupportedException();
        public override NodePath<MutableNode>? GetCurrentPath(MarkerConfig marker) => null;
    }

    [Fact]
    public void DefaultMarkerDataThrowsMismatchWithNullActualType()
    {
        IMarkerDataHelper helper = new TestMarkerDataHelper();

        var exception = Assert.Throws<MarkerConfigTypeMismatchException>(() => helper.GetCurrentPath(default));

        Assert.Equal(expected: typeof(MarkerConfig), actual: exception.ExpectedType);
        Assert.Null(exception.ActualType);
    }

    [Fact]
    public void MismatchedMarkerDataPreservesRuntimeActualType()
    {
        IMarkerDataHelper helper = new TestMarkerDataHelper();
        var data = new MarkerData("unexpected");

        var exception = Assert.Throws<MarkerConfigTypeMismatchException>(() => helper.GetCurrentPath(data));

        Assert.Equal(expected: typeof(string), actual: exception.ActualType);
    }

    [Fact]
    public void TheMarkerItselfIsReturnedAsIs()
    {
        using var tree = new TestTree();

        var marker = tree.Read<MarkerConfig>();

        Assert.Equal(expected: "Leaf", actual: marker.LayerName);
    }
}
