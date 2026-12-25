using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Anton.Utilities.Layers.Json;

public static class LayeredJsonServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the <see cref="LayerSerializer"/>, and what the module adds to it. The generated
        /// registration methods call it, once for each project. They add the configs themselves.
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public void AddLayeredJson(LayeredJsonModule module)
        {
            services.AddSingleton(module);
            services.AddOptions();
            services.TryAddSingleton<NodeDataKeyRegistry>();
            services.TryAddSingleton(CreateSerializer);
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IConfigureOptions<JsonSerializerOptions>, ConfigureLayeredJson>());
        }

        /// <summary>Changes the JSON options that <see cref="LayerSerializer"/> uses.</summary>
        public void ConfigureNodeDataJsonSerialization(Action<JsonSerializerOptions> configure)
        {
            services.Configure(name: LayerSerializer.OptionsName, configureOptions: configure);
        }
    }

    private static LayerSerializer CreateSerializer(IServiceProvider provider)
    {
        var options = provider.GetRequiredService<IOptionsMonitor<JsonSerializerOptions>>();
        return new(
            jsonOptions: options.Get(LayerSerializer.OptionsName),
            keys: provider.GetRequiredService<NodeDataKeyRegistry>());
    }
}

internal sealed class ConfigureLayeredJson(IEnumerable<LayeredJsonModule> modules)
    : IConfigureNamedOptions<JsonSerializerOptions>
{
    public void Configure(JsonSerializerOptions options)
    {
    }

    public void Configure(string? name, JsonSerializerOptions options)
    {
        if (name == LayerSerializer.OptionsName)
        {
            // The application can add resolvers for what its converters serialize.
            var resolver = new LayeredJsonResolver(modules.ToArray());
            options.TypeInfoResolverChain.Insert(index: 0, item: resolver);
        }
    }
}
