using System.Text.Json;
using Anton.Utilities.BasicOperations;
using Anton.Utilities.Layers.Json;
using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Layers.Tests.Sample;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.Layers.Tests;

public sealed class SerializationTests
{
    [Fact]
    public async Task EveryKindOfPropertySurvives()
    {
        using var source = new TestTree();
        var config = source.Root.Builder<RegistryConfig>().Value();
        Fill(config);
        string json = await source.Write();

        using var target = new TestTree();
        await target.ReadIntoRoot(json);

        var actual = target.Root.Builder<RegistryConfig>().Value();
        Assert.True(actual.SkipAttendance);
        Assert.Equal(expected: 4, actual: actual.MaxDistance);
        Assert.Equal(expected: TimeSpan.FromMinutes(1), actual: actual.Delay);
        Assert.Equal(expected: "name", actual: actual.Name);
        Assert.Equal(expected: new OptionalPercent(20), actual: actual.Threshold);
        Assert.False(actual.Bonus.HasValue);
        var credentials = Assert.IsType<ValueCredentialsSource>(actual.Credentials);
        Assert.Equal(expected: new(Login: "l", Password: "p"), actual: credentials.Value);
        Assert.Equal(expected: 3, actual: actual.Limits!.MaxRows);
        Assert.Equal(expected: ["a"], actual: actual.Tags);
        Assert.Equal(expected: [1, 2], actual: actual.Columns);
        Assert.Equal(expected: 1, actual: actual.Marks["one"]);
        Assert.Equal(expected: ["x"], actual: actual.Files);
        Assert.Equal(expected: ["M"], actual: actual.Groups.Select(x => x.Faculty));
        Assert.Equal(expected: LessonType.Lecture, actual: actual.Groups[0].Type);
        var task = Assert.IsType<FileTaskSource>(Assert.Single(actual.Sources));
        Assert.Equal(expected: "path", actual: task.Path);
        Assert.Equal(expected: [new(year: 2026, month: 1, day: 2)], actual: actual.Dates);
        Assert.Equal(expected: 1.5f, actual: actual.Appearance.Width);

        string again = await target.Write();
        Assert.Equal(expected: json, actual: again);
    }

    [Fact]
    public async Task UnsetValuesStayUnset()
    {
        using var source = new TestTree();
        source.Root.Builder<RegistryConfig>().Value();
        string json = await source.Write();

        using var target = new TestTree();
        await target.ReadIntoRoot(json);

        var actual = target.Root.Builder<RegistryConfig>().Value();
        Assert.Null(actual.MaxDistance);
        Assert.False(actual.Threshold.HasValue);
        Assert.Empty(actual.Tags);
        Assert.Null(actual.Columns);
    }

    [Fact]
    public async Task ReadValuesMergeIntoTheNode()
    {
        using var tree = new TestTree();
        tree.Root.Builder<RegistryConfig>().Value().Name = "kept";

        await tree.ReadIntoRoot("""[{"$LayerName":"","RegistryConfig":{"MaxDistance":9}}]""");

        var actual = tree.Root.Builder<RegistryConfig>().Value();
        Assert.Equal(expected: "kept", actual: actual.Name);
        Assert.Equal(expected: 9, actual: actual.MaxDistance);
    }

    [Fact]
    public async Task AnUnknownKeyIsNamed()
    {
        using var tree = new TestTree();

        var exception = await Assert.ThrowsAsync<InvalidConfigKeyException>(
            () => tree.ReadIntoRoot("""[{"Nope":{}}]"""));

        Assert.Equal(expected: "Nope", actual: exception.Key);
    }

    [Fact]
    public async Task ATruncatedFileIsRefused()
    {
        using var tree = new TestTree();

        await Assert.ThrowsAnyAsync<JsonException>(() => tree.ReadIntoRoot("""[{"RegistryConfig":{"""));
    }

    [Theory]
    [InlineData("[] []")]
    [InlineData("[]]")]
    [InlineData("[{}] x")]
    public async Task TextAfterTheLayersIsRefused(string json)
    {
        using var tree = new TestTree();

        await Assert.ThrowsAnyAsync<JsonException>(() => tree.ReadIntoRoot(json));
    }

    [Theory]
    [InlineData("""[{"RegistryConfig":{"MaxDistance":9}}] x""")]
    [InlineData("""[{"RegistryConfig":{"MaxDistance":9}},{"Nope":{}}]""")]
    [InlineData("""[{"RegistryConfig":{"MaxDistance":9}},{"RegistryConfig":{"MaxDistance":"a"}}]""")]
    public async Task AFileThatCannotBeReadChangesNothing(string json)
    {
        using var tree = new TestTree();
        var config = tree.Root.Builder<RegistryConfig>().Value();
        config.MaxDistance = 1;

        await Assert.ThrowsAnyAsync<Exception>(() => tree.ReadIntoRoot(json));

        Assert.Equal(expected: 1, actual: config.MaxDistance);
    }

    [Fact]
    public async Task ALineBreakAtTheEndIsFine()
    {
        using var tree = new TestTree();

        await tree.ReadIntoRoot("[]\n");
    }

    [Fact]
    public async Task AConverterOfTheApplicationIsUsed()
    {
        using var tree = new TestTree(services =>
        {
            services.ConfigureNodeDataJsonSerialization(options => options.Converters.Add(new HoursConverter()));
        });
        tree.Root.Builder<RegistryConfig>().Value().Delay = TimeSpan.FromHours(2);

        string json = await tree.Write();

        Assert.Contains(expectedSubstring: "\"Delay\":2", actualString: json);
    }

    [Fact]
    public async Task ValuesAreSavedWithoutAContainer()
    {
        var serializer = new LayerSerializer([TestsLayeredData.Json, PartsLayeredData.Json]);
        var source = new LayerStack();
        var savedLayer = source.Add(new("File"));
        var savedConfig = savedLayer.Builder<RegistryConfig>();
        Fill(savedConfig.Value());
        using var file = new MemoryStream();
        await serializer.SerializeValues(layers: source, output: file);

        file.Position = 0;
        var target = new LayerStack();
        await serializer.DeserializeValues(
            input: file,
            findLayer: (layer, _) => target.Add(layer!.Value));

        var actual = target.ConstructValue<RegistryConfig>();
        Assert.Equal(expected: "File", actual: target[0].Layer.Value);
        Assert.Equal(expected: 4, actual: actual!.MaxDistance);
        Assert.IsType<ValueCredentialsSource>(actual.Credentials);
    }

    private static void Fill(RegistryConfig config)
    {
        config.SkipAttendance = true;
        config.MaxDistance = 4;
        config.Delay = TimeSpan.FromMinutes(1);
        config.Name = "name";
        config.Threshold = new Percent(20);
        config.Credentials = new ValueCredentialsSource
        {
            Value = new(Login: "l", Password: "p"),
        };
        config.Limits = new()
        {
            MaxRows = 3,
        };
        config.Tags = ["a"];
        config.Columns = [1, 2];
        config.Marks["one"] = 1;
        config.Files = ["x"];
        config.Groups =
        [
            new()
            {
                Faculty = "M",
                Type = LessonType.Lecture,
            },
        ];
        config.Sources =
        [
            new FileTaskSource
            {
                Path = "path",
            },
        ];
        config.Dates = [new(year: 2026, month: 1, day: 2)];
        config.Appearance.Width = 1.5f;
    }

    private sealed class HoursConverter : System.Text.Json.Serialization.JsonConverter<TimeSpan>
    {
        public override TimeSpan Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            return TimeSpan.FromHours(reader.GetDouble());
        }

        public override void Write(
            Utf8JsonWriter writer,
            TimeSpan value,
            JsonSerializerOptions options)
        {
            writer.WriteNumberValue(value.TotalHours);
        }
    }
}
