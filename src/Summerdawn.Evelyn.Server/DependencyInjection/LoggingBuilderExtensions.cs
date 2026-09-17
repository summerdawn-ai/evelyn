using System.Globalization;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Provides logging extensions for the Server host.
/// </summary>
internal static class LoggingBuilderExtensions
{
    /// <summary>
    /// Configures console and optional file logging from application configuration.
    /// </summary>
    /// <param name="logging">The logging builder to configure.</param>
    /// <param name="configuration">The application configuration containing logging settings.</param>
    /// <returns>The same logging builder.</returns>
    internal static ILoggingBuilder AddEvelynLogging(this ILoggingBuilder logging, IConfiguration configuration)
    {
        logging.ClearProviders();
        logging.AddConfiguration(configuration.GetSection("Logging"));
        logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        string outputDirectory = configuration["Logging:File:OutputDirectory"]
            ?? Path.Combine(configuration["Evelyn:DataDirectory"] ?? EvelynOptions.DefaultDataDirectory, "Logs");
        string defaultLogFilePath = $"evelyn-{DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture).Replace(':', '-')}.log";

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
