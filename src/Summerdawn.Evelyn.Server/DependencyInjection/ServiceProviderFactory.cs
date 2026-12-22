using Summerdawn.Evelyn.Clients;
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
    internal static ServiceProvider Build(string[] settings, bool noDefaultSettings, bool verbose)
        => Build(Features.Core, settings, noDefaultSettings, verbose, noApplicationDataSettings: false);

    /// <summary>
    /// Builds services for initializing or editing settings before providers are fully configured.
    /// </summary>
    internal static ServiceProvider BuildForSetup(string[] settings, bool noDefaultSettings, bool verbose, bool noApplicationDataSettings = false)
        => Build(Features.Setup, settings, noDefaultSettings, verbose, noApplicationDataSettings);

    /// <summary>
    /// Builds a service provider for a configured remote A2A request without local Evelyn services.
    /// </summary>
    internal static ServiceProvider BuildForRemote(string[] settings, bool noDefaultSettings, bool verbose)
        => Build(Features.A2A, settings, noDefaultSettings, verbose, noApplicationDataSettings: false);

    private static ServiceProvider Build(Features features, string[] settings, bool noDefaultSettings, bool verbose, bool noApplicationDataSettings)
    {
        var builder = Host.CreateApplicationBuilder();

        builder.Configuration.AddEvelynSettings<Program.AssemblyMarker>(noDefaultSettings, noApplicationDataSettings, settings, verbose);

        builder.Logging.AddEvelynLogging(builder.Configuration);

        if (features.HasFlag(Features.Core))
        {
            // Register core Evelyn services.
            builder.Services.AddEvelynServices(builder.Configuration);

            // Register command handlers.
            builder.Services.AddTransient<HealthCommandHandler>();
            builder.Services.AddTransient<LoginLogoutCommandHandler>();
            builder.Services.AddTransient<PipelineCommandHandler>();
            builder.Services.AddTransient<AskCommandHandler>();
        }

        if (features.HasFlag(Features.Setup))
        {
            // Register setup command handlers.
            builder.Services.AddTransient<InitCommandHandler>();
            builder.Services.AddTransient<ConfigCommandHandler>();
        }

        if (features.HasFlag(Features.A2A))
        {
            // Register A2A HTTP client.
            builder.Services.Configure<A2AClientOptions>(builder.Configuration.GetSection("Evelyn:Remote"));
            builder.Services.AddHttpClient<A2AClient>();

            // Register command handler.
            builder.Services.AddTransient<AskCommandHandler>();
        }

        return builder.Services.BuildServiceProvider();
    }

    [Flags]
    private enum Features
    {
        Core = 1,
        Setup = 2,
        A2A = 4,
    }
}
