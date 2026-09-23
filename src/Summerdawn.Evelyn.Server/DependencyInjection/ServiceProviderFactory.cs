using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Builds the service provider used by non-hosting Server commands.
/// </summary>
internal static class ServiceProviderFactory
{
    /// <summary>
    /// Builds one configured service provider for a command invocation.
    /// </summary>
    internal static ServiceProvider Build(string[] settings, bool noDefaultSettings, bool verbose, bool noApplicationDataSettings = false)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddEvelynSettings<RootCommand>(noDefaultSettings, noApplicationDataSettings, settings, verbose);
        builder.Logging.AddEvelynLogging(builder.Configuration);
        builder.Services.AddEvelynServices(builder.Configuration);
        builder.Services.AddTransient<InitCommandHandler>();
        builder.Services.AddTransient<ConfigCommandHandler>();
        builder.Services.AddTransient<HealthCommandHandler>();
        return builder.Services.BuildServiceProvider();
    }
}
