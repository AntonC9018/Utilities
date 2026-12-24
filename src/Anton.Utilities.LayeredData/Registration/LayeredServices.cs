using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.LayeredData;

/// <summary>Finds operations for generated code, and names the missing registration.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LayeredServices
{
    public static IMerger<T> Merger<T>(IServiceProvider services, string registrationMethod)
    {
        return Get<IMerger<T>, T>(services: services, registrationMethod: registrationMethod);
    }

    public static IBasicOperations<T> Operations<T>(IServiceProvider services, string registrationMethod)
    {
        return Get<IBasicOperations<T>, T>(services: services, registrationMethod: registrationMethod);
    }

    public static IDataMapper<TFrom, TTo> Mapper<TFrom, TTo>(
        IServiceProvider services,
        string registrationMethod)
    {
        return Get<IDataMapper<TFrom, TTo>, TFrom>(services: services, registrationMethod: registrationMethod);
    }

    private static TService Get<TService, T>(IServiceProvider services, string registrationMethod)
        where TService : class
    {
        if (services.GetService<TService>() is not { } service)
        {
            throw new LayeredDataNotRegisteredException(
                type: typeof(T),
                registrationMethod: registrationMethod);
        }
        return service;
    }
}
