using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Anton.Utilities.LayeredData;

public static class LayeredDataServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds what every project with layered data needs. The generated registration methods call
        /// it. The application adds its own <see cref="IMarkerDataHelper"/>.
        /// </summary>
        public void AddLayeredData()
        {
            services.TryAddSingleton<TreeBuilder>();
            services.TryAddSingleton<TreeSerializer>();
            services.TryAddSingleton(static provider =>
            {
                return new NodeDataKeyRegistry(provider.GetServices<NodeDataDescriptor>());
            });
            services.TryAddSingleton<DataSourceRegistry>();
            services.TryAddScoped<DataProvider>();
            services.TryAddScoped(service: typeof(DataProvider<>), implementationType: typeof(DataProvider<>));

            services.AddOptions();
            services.TryAddSingleton<LayeredJsonResolver>();
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IConfigureOptions<JsonSerializerOptions>, ConfigureLayeredJson>());
        }

        /// <summary>Changes the JSON options that <see cref="TreeSerializer"/> uses.</summary>
        public void ConfigureNodeDataJsonSerialization(Action<JsonSerializerOptions> configure)
        {
            services.Configure(name: TreeSerializer.ServiceKey, configureOptions: configure);
        }
    }
}

internal sealed class ConfigureLayeredJson(LayeredJsonResolver resolver)
    : IConfigureNamedOptions<JsonSerializerOptions>
{
    public void Configure(JsonSerializerOptions options)
    {
    }

    public void Configure(string? name, JsonSerializerOptions options)
    {
        if (name == TreeSerializer.ServiceKey)
        {
            // The application can add resolvers for what its converters serialize.
            options.TypeInfoResolverChain.Insert(index: 0, item: resolver);
        }
    }
}
