using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.DevHarness.Commands;

namespace Summerdawn.Evelyn.DevHarness.DependencyInjection;

/// <summary>
/// Builds the DevHarness service provider with Evelyn configuration and logging.
/// </summary>
internal static class ServiceProviderFactory
{
    /// <summary>
    /// Builds the service provider used to execute one DevHarness command.
    /// </summary>
    /// <returns>The configured service provider.</returns>
    internal static ServiceProvider Build(string[] settings, bool noDefaultSettings, bool verbose, bool disableLogging)
    {
        var builder = Host.CreateApplicationBuilder();

        builder.Configuration.AddEvelynSettings<Program.AssemblyMarker>(noDefaultSettings, noApplicationDataSettings: false, settings, verbose);

        builder.Logging.AddEvelynLogging(builder.Configuration, disableLogging);

        // Register core Evelyn services.
        builder.Services.AddEvelynServices(builder.Configuration);

        // Register command handler.
        builder.Services.AddTransient<CommandHandler>();

        return builder.Services.BuildServiceProvider();
    }
}
