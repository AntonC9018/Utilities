using System.Text;
using System.Text.Json;
using Anton.Utilities.LayeredData.Tests.Parts;
using Anton.Utilities.LayeredData.Tests.Sample;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData.Tests;

public sealed class SerializationTests
{
    [Fact]
    public async Task EveryKindOfPropertySurvives()
    {
        using var source = new TestTree();
        var config = source.Root.Builder<RegistryConfig>().Value();
        Fill(config);
        string json = await Write(source);

        using var target = new TestTree();
        await Read(tree: target, json: json);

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

        string again = await Write(target);
        Assert.Equal(expected: json, actual: again);
    }

    [Fact]
    public async Task UnsetValuesStayUnset()
    {
        using var source = new TestTree();
        source.Root.Builder<RegistryConfig>().Value();
        string json = await Write(source);

        using var target = new TestTree();
        await Read(tree: target, json: json);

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

        await Read(tree: tree, json: """[{"$LayerName":"","RegistryConfig":{"MaxDistance":9}}]""");

        var actual = tree.Root.Builder<RegistryConfig>().Value();
        Assert.Equal(expected: "kept", actual: actual.Name);
        Assert.Equal(expected: 9, actual: actual.MaxDistance);
    }

    [Fact]
    public async Task AnUnknownKeyIsNamed()
    {
        using var tree = new TestTree();

        var exception = await Assert.ThrowsAsync<InvalidConfigKeyException>(
            () => Read(tree: tree, json: """[{"Nope":{}}]"""));

        Assert.Equal(expected: "Nope", actual: exception.Key);
    }

    [Fact]
    public async Task ATruncatedFileIsRefused()
    {
        using var tree = new TestTree();

        await Assert.ThrowsAnyAsync<JsonException>(() => Read(tree: tree, json: """[{"RegistryConfig":{"""));
    }

    [Fact]
    public async Task AConverterOfTheApplicationIsUsed()
    {
        using var tree = new TestTree(services =>
        {
            services.ConfigureNodeDataJsonSerialization(options => options.Converters.Add(new HoursConverter()));
        });
        tree.Root.Builder<RegistryConfig>().Value().Delay = TimeSpan.FromHours(2);

        string json = await Write(tree);

        Assert.Contains(expectedSubstring: "\"Delay\":2", actualString: json);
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

    private static async Task<string> Write(TestTree tree)
    {
        var serializer = tree.Services.GetRequiredService<TreeSerializer>();
        using var output = new MemoryStream();
        await serializer.SerializeValues(layers: [tree.Root.Node], output: output);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static async Task Read(TestTree tree, string json)
    {
        var serializer = tree.Services.GetRequiredService<TreeSerializer>();
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        using var input = new MemoryStream(bytes);
        await serializer.DeserializeValues(input: input, findLayer: (_, _) => tree.Root);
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
