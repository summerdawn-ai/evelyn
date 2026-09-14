using System.Globalization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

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
        builder.Configuration.AddEvelynSettings<AssemblyMarker>(noDefaultSettings, noApplicationDataSettings: false, settings, verbose);

        if (disableLogging)
        {
            builder.Logging.AddFilter<ConsoleLoggerProvider>(null, LogLevel.None);
        }
        else
        {
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

            string outputDirectory = builder.Configuration["Logging:File:OutputDirectory"]
                ?? Path.Combine(builder.Configuration["Evelyn:DataDirectory"] ?? EvelynOptions.DefaultDataDirectory, "Logs");
            string defaultLogFilePath = $"evelyn-{DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture).Replace(':', '-')}.log";

            // Make sure log directory exists if file logging is enabled.
            if (!string.Equals(builder.Configuration["Logging:File:LogLevel:Default"], nameof(LogLevel.None), StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            builder.Logging.AddFile(options =>
            {
                options.RootPath = outputDirectory;
                options.Files ??= [new() { Path = defaultLogFilePath }];
            });
        }

        builder.Services.AddEvelynServices(builder.Configuration);
        builder.Services.AddTransient<CommandHandler>();
        return builder.Services.BuildServiceProvider();
    }

    private sealed class AssemblyMarker;
}
