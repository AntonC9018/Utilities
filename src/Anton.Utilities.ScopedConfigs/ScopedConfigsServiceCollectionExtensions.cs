using Anton.Utilities.Layers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Anton.Utilities.ScopedConfigs;

public static class ScopedConfigsServiceCollectionExtensions
{
    /// <summary>
    /// Adds what reads configs in a scope. The generated registration methods call it. The
    /// application adds its own <see cref="IMarkerDataHelper"/>.
    /// </summary>
    public static void AddScopedConfigs(this IServiceCollection services)
    {
        services.TryAddSingleton(static provider => new TreeBuilder(provider));
        services.TryAddSingleton<NodeDataKeyRegistry>();
        services.TryAddScoped<DataProvider>();
        services.TryAddScoped(service: typeof(DataProvider<>), implementationType: typeof(DataProvider<>));
    }
}
