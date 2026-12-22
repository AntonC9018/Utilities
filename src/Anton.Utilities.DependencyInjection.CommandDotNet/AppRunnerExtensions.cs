using Anton.Utilities.DependencyInjection.ScopePlans;
using CommandDotNet;
using Microsoft.Extensions.DependencyInjection;

namespace Anton.Utilities.DependencyInjection.CommandDotNet;

public static class AppRunnerExtensions
{
    /// <summary>
    /// Makes the commands registered in <paramref name="services"/> get their constructor parameters
    /// from it, each run in an invocation scope of its own. Other commands work as without it,
    /// but cannot take a type that a registered one takes.
    /// </summary>
    /// <remarks>
    /// Run one command at a time: a CommandDotNet runner cannot run several in parallel.
    /// </remarks>
    /// <param name="runner">The runner of the app's commands.</param>
    /// <param name="services">Complete by now; what is added later may be missed.</param>
    /// <param name="buildContainer">
    /// Builds the container, and disposes it when it fails afterwards. By default the container
    /// validates its registrations and scopes.
    /// </param>
    /// <returns>
    /// Owns the container, which is built when the first registered command runs. Dispose it after the
    /// last run.
    /// </returns>
    public static CommandServices UseServices(
        this AppRunner runner,
        IServiceCollection services,
        Func<IServiceCollection, ServiceProvider>? buildContainer = null)
    {
        services.RequireScopePlans();
        var commandServices = new CommandServices(services, buildContainer ?? BuildValidated);
        runner.Configure(commandServices.Attach);
        return commandServices;
    }

    private static ServiceProvider BuildValidated(IServiceCollection services)
    {
        var options = new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        };
        return services.BuildServiceProvider(options);
    }
}
