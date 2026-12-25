using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Layers.Tests.Sample;
using Anton.Utilities.ScopedConfigs;

namespace Anton.Utilities.Layers.Tests;

public sealed class MergeTests : IDisposable
{
    private readonly TestTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private RegistryConfig AtRoot => _tree.Root.Builder<RegistryConfig>().Value();
    private RegistryConfig AtLeaf => _tree.Leaf.Builder<RegistryConfig>().Value();
    private RegistryConfig Merged => _tree.Read<RegistryConfig>();

    [Fact]
    public void AValueOfALowerLayerWins()
    {
        AtRoot.MaxDistance = 1;
        AtRoot.SkipAttendance = true;
        AtLeaf.MaxDistance = 5;

        Assert.Equal(expected: 5, actual: Merged.MaxDistance);
        Assert.True(Merged.SkipAttendance);
    }

    [Fact]
    public void AConfigThatNoLayerTouchesIsNull()
    {
        var provider = (DataProvider) _tree.Services.GetService(typeof(DataProvider))!;

        Assert.Null(provider.Get<RegistryConfig>());
        Assert.Null(provider.Get<BuiltRegistryConfig>());
    }

    [Fact]
    public void AnUnsetWrapperKeepsTheInheritedValue()
    {
        AtRoot.Threshold = new Percent(30);
        AtLeaf.Name = "leaf";

        Assert.Equal(expected: new OptionalPercent(30), actual: Merged.Threshold);
    }

    [Fact]
    public void AListReplacesTheInheritedOneUnlessItIsEmpty()
    {
        AtRoot.Tags = ["a", "b"];
        AtRoot.Files = ["x"];
        AtLeaf.Tags = ["c"];

        Assert.Equal(expected: ["c"], actual: Merged.Tags);
        Assert.Equal(expected: ["x"], actual: Merged.Files);
    }

    [Fact]
    public void AnEmptyNullableListClearsTheInheritedOne()
    {
        AtRoot.Columns = [1, 2];
        Assert.Equal(expected: [1, 2], actual: Merged.Columns);

        AtLeaf.Columns = [];
        Assert.Empty(Merged.Columns!);
    }

    [Fact]
    public void ItemsWithTheSameKeyMergeAndOthersAreAppended()
    {
        AtRoot.Groups =
        [
            Rule(faculty: "M", subGroup: 1, teacher: "A"),
            Rule(faculty: "M", subGroup: 2, teacher: "B"),
        ];
        var changed = Rule(faculty: "M", subGroup: 2, teacher: null);
        changed.Type = LessonType.Lecture;
        AtLeaf.Groups = [changed, Rule(faculty: "I", subGroup: null, teacher: "C")];

        var groups = Merged.Groups;

        Assert.Equal(expected: ["A", "B", "C"], actual: groups.Select(x => x.Teacher));
        Assert.Equal(expected: [null, LessonType.Lecture, null], actual: groups.Select(x => x.Type));
    }

    [Fact]
    public void HierarchyItemsMergeByTypeAndKey()
    {
        AtRoot.Sources = [File(path: "a", sheet: "first")];
        AtLeaf.Sources =
        [
            File(path: "a", firstRow: 3),
            File(path: "b"),
        ];

        var sources = Merged.Sources.Cast<FileTaskSource>()
            .ToArray();

        Assert.Equal(expected: ["a", "b"], actual: sources.Select(x => x.Path));
        Assert.Equal(expected: "first", actual: sources[0].Sheet);
        Assert.Equal(expected: 3, actual: sources[0].FirstRow);
    }

    [Fact]
    public void ImmutablePartsAreReplacedWhole()
    {
        AtRoot.Credentials = new ConfigCredentialsSource();
        var source = new ValueCredentialsSource
        {
            Value = new(Login: "l", Password: "p"),
        };
        AtLeaf.Credentials = source;

        Assert.Same(expected: source, actual: Merged.Credentials);
    }

    [Fact]
    public void PartsMergeOneByOne()
    {
        AtRoot.Limits = Limits(maxRows: 1);
        AtLeaf.Limits = Limits(delay: TimeSpan.FromSeconds(1));
        AtRoot.Appearance.Paint("red");
        AtLeaf.Appearance.Width = 2;

        var merged = Merged;

        Assert.Equal(expected: 1, actual: merged.Limits!.MaxRows);
        Assert.Equal(expected: TimeSpan.FromSeconds(1), actual: merged.Limits.Delay);
        Assert.Equal(expected: "red", actual: merged.Appearance.Color);
        Assert.Equal(expected: 2, actual: merged.Appearance.Width);
    }

    [Fact]
    public void AMergeMethodDecidesForItsProperty()
    {
        var first = new DateOnly(year: 2026, month: 1, day: 1);
        var second = first.AddDays(1);
        AtRoot.Dates = [first];
        AtLeaf.Dates = [second];

        Assert.Equal(expected: [first, second], actual: Merged.Dates);
    }

    [Fact]
    public void ReadingLeavesTheLayersAlone()
    {
        AtRoot.Groups = [Rule(faculty: "M", subGroup: 1, teacher: "A")];
        AtRoot.Tags = ["a"];
        AtRoot.Marks["one"] = 1;
        AtRoot.Limits = Limits(maxRows: 1);
        AtLeaf.Groups = [Rule(faculty: "M", subGroup: 1, teacher: "B")];
        AtLeaf.Limits = Limits(maxRows: 2);

        var merged = Merged;
        merged.Tags.Add("b");
        merged.Marks["two"] = 2;
        merged.Appearance.Width = 5;

        Assert.Equal(expected: "A", actual: AtRoot.Groups[0].Teacher);
        Assert.Equal(expected: 1, actual: AtRoot.Limits.MaxRows);
        Assert.Equal(expected: ["a"], actual: AtRoot.Tags);
        Assert.Equal(expected: ["one"], actual: AtRoot.Marks.Keys);
        Assert.Null(AtRoot.Appearance.Width);
    }

    [Fact]
    public void ADictionaryKeepsItsComparer()
    {
        AtRoot.Marks["one"] = 1;

        Assert.Equal(expected: 1, actual: Merged.Marks["ONE"]);
    }

    [Fact]
    public void ACopyIsIndependent()
    {
        AtRoot.Tags = ["a"];
        AtRoot.Groups = [Rule(faculty: "M", subGroup: 1, teacher: "A")];

        var copy = _tree.Leaf.Builder<RegistryConfig>()
            .CopyValue(AtRoot);
        copy.Tags.Add("b");
        copy.Groups[0].Teacher = "B";

        Assert.Equal(expected: ["a"], actual: AtRoot.Tags);
        Assert.Equal(expected: "A", actual: AtRoot.Groups[0].Teacher);
    }

    [Fact]
    public void AnUpdateSeesWhatTheLayersAboveSet()
    {
        AtRoot.MaxDistance = 3;
        _tree.Leaf.Builder<RegistryConfig>()
            .Enable()
            .UpdateActions
            .Add(new Increment());

        Assert.Equal(expected: 4, actual: Merged.MaxDistance);
        Assert.Equal(expected: 3, actual: AtRoot.MaxDistance);
    }

    [Fact]
    public void HandwrittenOperationsAreUsed()
    {
        _tree.Root.Builder<CountingConfig>()
            .Value()
            .Add(2);
        _tree.Leaf.Builder<CountingConfig>()
            .Value()
            .Add(3);

        Assert.Equal(expected: "5 from 2 layers", actual: _tree.Read<CountReport>().Text);
    }

    private static GroupRule Rule(
        string faculty,
        int? subGroup,
        string? teacher)
    {
        return new()
        {
            Faculty = faculty,
            SubGroup = subGroup,
            Teacher = teacher,
        };
    }

    private static FileTaskSource File(
        string path,
        string? sheet = null,
        int? firstRow = null)
    {
        return new()
        {
            Path = path,
            Sheet = sheet,
            FirstRow = firstRow,
        };
    }

    private static Limits Limits(int? maxRows = null, TimeSpan? delay = null)
    {
        return new()
        {
            MaxRows = maxRows,
            Delay = delay,
        };
    }

    private sealed class Increment : IUpdater<RegistryConfig>
    {
        public RegistryConfig Update(RegistryConfig current, UpdateContext context)
        {
            current.MaxDistance++;
            return current;
        }
    }
}
