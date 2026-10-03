using System.Globalization;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.DevHarness.DependencyInjection;

/// <summary>
/// Provides logging extensions for the DevHarness host.
/// </summary>
internal static class LoggingBuilderExtensions
{
    /// <summary>
    /// Configures console and optional file logging from application configuration.
    /// </summary>
    /// <param name="logging">The logging builder to configure.</param>
    /// <param name="configuration">The application configuration containing logging settings.</param>
    /// <param name="disableLogging">Whether console logging is disabled for the command.</param>
    /// <returns>The same logging builder.</returns>
    internal static ILoggingBuilder AddEvelynLogging(this ILoggingBuilder logging, IConfiguration configuration, bool disableLogging)
    {
        if (disableLogging)
        {
            logging.AddFilter<ConsoleLoggerProvider>(null, LogLevel.None);
            return logging;
        }

        logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        logging.AddConfiguration(configuration.GetSection("Logging"));

        string outputDirectory = configuration["Logging:File:OutputDirectory"]
            ?? Path.Combine(configuration["Evelyn:DataDirectory"] ?? EvelynOptions.DefaultDataDirectory, "Logs");
        string defaultLogFilePath = $"evelyn-{DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture).Replace(':', '-')}.log";

        // File logging is opt-in; an absent or invalid level leaves only console logging enabled.
        if (Enum.TryParse<LogLevel>(configuration["Logging:File:LogLevel:Default"], ignoreCase: true, out var fileLogLevel)
            && fileLogLevel != LogLevel.None)
        {
            Directory.CreateDirectory(outputDirectory);

            logging.AddFile(options =>
            {
                options.RootPath = outputDirectory;
                options.Files ??= [new() { Path = defaultLogFilePath }];
            });
        }

        return logging;
    }
}
