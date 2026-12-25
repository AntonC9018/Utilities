using System.Collections.Immutable;
using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Anton.Utilities.BasicOperations;
using Anton.Utilities.Layers.Json;
using Anton.Utilities.Layers.Tests.Parts;
using Anton.Utilities.Layers.Tests.Sample;
using Anton.Utilities.ScopedConfigs;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.Layers.Tests;

public sealed class UnusualValueTests : IDisposable
{
    private readonly TestTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private UnusualConfig AtRoot => ConfigOf(_tree);
    private UnusualConfig AtLeaf => _tree.Leaf.Builder<UnusualConfig>().Value();
    private UnusualConfig Merged => _tree.Read<UnusualConfig>();

    [Fact]
    public void AnEmptyNullableKeyedListClearsTheInheritedOne()
    {
        AtRoot.Rules = [Rule("M")];
        AtLeaf.Owner = "leaf";
        Assert.Single(Merged.Rules!);

        AtLeaf.Rules = [];
        Assert.Empty(Merged.Rules!);
    }

    [Fact]
    public void AnUnsetRequiredPropertyKeepsTheInheritedValue()
    {
        AtRoot.Owner = "root";
        AtLeaf.Codes = [1];

        Assert.Equal(expected: "root", actual: Merged.Owner);
    }

    [Fact]
    public void ReadingDoesNotShareNestedCollections()
    {
        AtRoot.Rows = [[1, 2]];

        Merged.Rows[0].Clear();

        Assert.Equal(expected: [1, 2], actual: AtRoot.Rows[0]);
    }

    [Fact]
    public void ADerivedObjectIsRefusedInsteadOfLosingItsValues()
    {
        var shared = _tree.Root.Builder<SharedConfig>().Value();
        shared.Frame = new RoundedFrame();

        var exception = Assert.Throws<DerivedValueException>(() => _tree.Read<SharedConfig>());

        Assert.Equal(expected: typeof(Frame), actual: exception.DeclaredType);
        Assert.Equal(expected: typeof(RoundedFrame), actual: exception.ActualType);
    }

    [Fact]
    public void AHandwrittenMergerOfAnotherProjectIsUsed()
    {
        AtRoot.Route = RouteTo("a");
        AtLeaf.Route = RouteTo("b");

        Assert.Equal(expected: ["a", "b"], actual: Merged.Route!.Stops);
        Assert.Equal(expected: ["a"], actual: AtRoot.Route!.Stops);
    }

    [Fact]
    public void AnImmutableArrayThatNobodyCreatedIsEmpty()
    {
        AtRoot.Owner = "root";

        Assert.Empty(_tree.Read<BuiltUnusualConfig>().Codes);
    }

    [Fact]
    public async Task UnsetValuesAreLeftOut()
    {
        AtRoot.Owner = "root";

        string json = await _tree.Write();

        Assert.Equal(expected: """[{"$LayerName":"","UnusualConfig":{"Owner":"root"}}]""", actual: json);
    }

    [Fact]
    public async Task ANullConfigSetsNothing()
    {
        await _tree.ReadIntoRoot("""[{"UnusualConfig":null}]""");

        var provider = _tree.Services.GetRequiredService<DataProvider<UnusualConfig>>();
        Assert.Null(provider.Get());
    }

    [Fact]
    public async Task ATypeWithoutSerializedFormIsNamedWhenItIsSet()
    {
        AtRoot.Background = Color.Red;

        // The serializer wraps the exception to add where the value is.
        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => _tree.Write());

        var cause = Assert.IsType<NoSerializedFormException>(exception.InnerException);
        Assert.Equal(expected: typeof(Color), actual: cause.Type);
        Assert.Contains(expectedSubstring: "$.Background", actualString: exception.Message);
    }

    [Fact]
    public async Task AConverterOfTheApplicationGivesATypeItsSerializedForm()
    {
        using var tree = new TestTree(AddColorConverter);
        ConfigOf(tree).Background = Color.Red;

        string json = await tree.Write();
        using var target = new TestTree(AddColorConverter);
        await target.ReadIntoRoot(json);

        var saved = ConfigOf(target);
        Assert.Contains(expectedSubstring: "\"Background\":\"Red\"", actualString: json);
        Assert.Equal(expected: Color.Red, actual: saved.Background);
        return;

        static void AddColorConverter(IServiceCollection services)
        {
            services.ConfigureNodeDataJsonSerialization(options =>
            {
                options.Converters.Add(new ColorConverter());
            });
        }
    }

    [Fact]
    public async Task ATypeWithoutSerializedFormIsNamedWhenTheApplicationWrapsTheResolver()
    {
        using var tree = new TestTree(services =>
        {
            services.PostConfigure<JsonSerializerOptions>(LayerSerializer.OptionsName, options =>
            {
                options.TypeInfoResolver = options.TypeInfoResolver!.WithAddedModifier(_ => {});
            });
        });
        ConfigOf(tree).Background = Color.Red;

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => tree.Write());

        var cause = Assert.IsType<NoSerializedFormException>(exception.InnerException);
        Assert.Equal(expected: typeof(Color), actual: cause.Type);
    }

    [Fact]
    public async Task AModifierOfTheApplicationChangesAFormOnce()
    {
        using var tree = new TestTree(services =>
        {
            services.PostConfigure<JsonSerializerOptions>(LayerSerializer.OptionsName, options =>
            {
                options.TypeInfoResolverChain.Add(new DefaultJsonTypeInfoResolver());
                options.TypeInfoResolver = options.TypeInfoResolver!.WithAddedModifier(AddKind);
            });
        });
        ConfigOf(tree).Background = Color.Red;

        string json = await tree.Write();

        Assert.Contains(expectedSubstring: "\"Kind\":\"color\"", actualString: json);
        return;

        static void AddKind(JsonTypeInfo info)
        {
            if (info.Type != typeof(Color))
            {
                return;
            }

            var kind = info.CreateJsonPropertyInfo(propertyType: typeof(string), name: "Kind");
            kind.Get = static _ => "color";
            info.Properties.Add(kind);
        }
    }

    [Theory]
    [InlineData(JsonIgnoreCondition.Never)]
    [InlineData(JsonIgnoreCondition.WhenWritingNull)]
    public async Task UnsetConstructorArgumentsSurvive(JsonIgnoreCondition condition)
    {
        using var source = new TestTree(Configure);
        var address = new Address(City: "Chisinau", Street: null, Floor: null);
        var period = new Period(First: 1, Last: null, Direction: Direction.Forward);
        ConfigOf(source).Address = address;
        ConfigOf(source).Period = period;

        string json = await source.Write();
        using var target = new TestTree(Configure);
        await target.ReadIntoRoot(json);

        var config = ConfigOf(target);
        Assert.Equal(expected: address, actual: config.Address);
        Assert.Equal(expected: period, actual: config.Period);
        return;

        void Configure(IServiceCollection services)
        {
            services.ConfigureNodeDataJsonSerialization(options =>
            {
                options.DefaultIgnoreCondition = condition;
            });
        }
    }

    [Fact]
    public async Task AMissingConstructorArgumentIsRefused()
    {
        const string json = """
            [{"RegistryConfig":{"Credentials":{
                "$type":"ValueCredentialsSource",
                "Value":{"Login":"me"}
            }}}]
            """;

        var exception = await Assert.ThrowsAsync<JsonException>(() => _tree.ReadIntoRoot(json));

        Assert.Contains(expectedSubstring: nameof(Credentials.Password), actualString: exception.Message);
    }

    [Fact]
    public async Task NumbersAreReadTheWayTheOptionsSay()
    {
        using var tree = new TestTree(services =>
        {
            services.ConfigureNodeDataJsonSerialization(options =>
            {
                options.NumberHandling = JsonNumberHandling.AllowReadingFromString;
            });
        });

        await tree.ReadIntoRoot("""[{"RegistryConfig":{"MaxDistance":"3","Columns":["4"],"Marks":{"one":"5"}}}]""");

        var config = tree.Root.Builder<RegistryConfig>().Value();
        Assert.Equal(expected: 3, actual: config.MaxDistance);
        Assert.Equal(expected: [4], actual: config.Columns!);
        Assert.Equal(expected: 5, actual: config.Marks["one"]);
    }

    [Fact]
    public async Task ADictionaryKeepsItsComparer()
    {
        await _tree.ReadIntoRoot("""[{"RegistryConfig":{"Marks":{"one":1}}}]""");

        var config = _tree.Root.Builder<RegistryConfig>().Value();
        Assert.Equal(expected: 1, actual: config.Marks["ONE"]);
    }

    [Fact]
    public async Task APrivateSetterIsSaved()
    {
        var config = _tree.Root.Builder<RegistryConfig>().Value();
        config.Appearance.Paint("red");

        string json = await _tree.Write();
        using var target = new TestTree();
        await target.ReadIntoRoot(json);

        var saved = target.Root.Builder<RegistryConfig>().Value();
        Assert.Equal(expected: "red", actual: saved.Appearance.Color);
    }

    private static UnusualConfig ConfigOf(TestTree tree)
    {
        return tree.Root.Builder<UnusualConfig>()
            .Value();
    }

    private static GroupRule Rule(string faculty)
    {
        return new()
        {
            Faculty = faculty,
        };
    }

    private static Route RouteTo(string stop)
    {
        return new()
        {
            Stops = [stop],
        };
    }

    private sealed class RoundedFrame : Frame;

    private sealed class ColorConverter : JsonConverter<Color>
    {
        public override Color Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            return Color.FromName(reader.GetString()!);
        }

        public override void Write(
            Utf8JsonWriter writer,
            Color value,
            JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.Name);
        }
    }
}
