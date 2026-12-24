using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Anton.Utilities.LayeredData;

/// <summary>
/// Registers the layered data of one project. Called by the generated registration method.
/// Handwritten implementations are added, so they win over generated ones, which only fill gaps.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct LayeredDataModule
{
    private readonly IServiceCollection _services;

    private LayeredDataModule(IServiceCollection services)
    {
        _services = services;
    }

    /// <summary>Returns false when the project was already registered.</summary>
    public static bool TryBegin<TModule>(IServiceCollection services, out LayeredDataModule module)
        where TModule : class, new()
    {
        module = new(services);
        services.AddLayeredData();
        if (services.Any(x => x.ServiceType == typeof(TModule)))
        {
            return false;
        }

        services.AddSingleton<TModule>();
        return true;
    }

    public void Config<T>()
        where T : class, INodeData<T>
    {
        _services.AddSingleton<NodeDataDescriptor>(new NodeDataDescriptor<T>());
        _services.AddSingleton<DataSource>(new ConfigDataSource<T>());
    }

    /// <summary>Lets <see cref="DataProvider{T}"/> read the built class of a config.</summary>
    public void BuiltConfig<TConfig, TBuilt>()
        where TConfig : class, INodeData<TConfig>
        where TBuilt : class, ILayeredData
    {
        _services.AddSingleton<DataSource>(new BuiltDataSource<TConfig, TBuilt>());
    }

    public void Mapper<TFrom, TTo>(Func<IServiceProvider, IDataMapper<TFrom, TTo>> create)
    {
        _services.TryAddSingleton(create);
    }

    public void Operations<T, TOperations>(Func<IServiceProvider, TOperations> create)
        where TOperations : class, IMerger<T>, IBasicOperations<T>
    {
        _services.TryAddSingleton<IMerger<T>>(create);
        _services.TryAddSingleton<IBasicOperations<T>>(create);
    }

    public void KeyComparer<T>(IKeyEqualityComparer<T> comparer)
    {
        _services.TryAddSingleton(comparer);
    }

    public void Immutable<T>()
    {
        _services.TryAddSingleton<IMerger<T>, ImmutableOperations<T>>();
        _services.TryAddSingleton<IBasicOperations<T>, ImmutableOperations<T>>();
    }

    /// <param name="registrationMethod">Registers the operations of the items.</param>
    public void KeyedList<T>(string registrationMethod)
        where T : class
    {
        Operations<List<T>, KeyedListOperations<T>>(services =>
        {
            return new(services: services, registrationMethod: registrationMethod);
        });
    }

    public void OpenHierarchy<TRoot>()
        where TRoot : class
    {
        _services.TryAddSingleton<OpenHierarchyOperations<TRoot>>();
        Operations<TRoot, OpenHierarchyOperations<TRoot>>(Create);
        _services.TryAddSingleton<IKeyEqualityComparer<TRoot>>(Create);
        return;

        static OpenHierarchyOperations<TRoot> Create(IServiceProvider services)
        {
            return services.GetRequiredService<OpenHierarchyOperations<TRoot>>();
        }
    }

    public void OpenHierarchyMember<TRoot, T>()
        where TRoot : class
        where T : class, TRoot
    {
        var member = new OpenHierarchyMember<TRoot, T>();
        _services.AddSingleton<OpenHierarchyMember<TRoot>>(member);
        _services.AddSingleton<OpenHierarchyMember>(member);
    }

    public void Handwritten<
        TService,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>()
        where TService : class
        where TImplementation : class, TService
    {
        _services.AddSingleton<TService, TImplementation>();
    }

    public void Json(IJsonTypeInfoResolver resolver)
    {
        _services.AddSingleton(new LayeredJsonModule(resolver));
    }
}
