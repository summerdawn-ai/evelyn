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
        // Replace host defaults with Evelyn's configured console and optional file providers.
        logging.ClearProviders();
        logging.AddConfiguration(configuration.GetSection("Logging"));
        logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        // Allow an explicit log directory; otherwise keep logs under Evelyn's data directory.
        string outputDirectory = configuration["Logging:File:OutputDirectory"]
            ?? Path.Combine(configuration["Evelyn:DataDirectory"] ?? EvelynSection.DefaultDataDirectory, "Logs");

        // Give each host run a distinct filename while allowing the provider to split oversized files.
        // Karambolo enforces MaxFileSize only for paths containing a <counter> placeholder; it increments the counter to continue in a new file when the size limit is reached.
        string defaultLogFilePath = $"evelyn-{DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture).Replace(':', '-')}-<counter>.log";
        const int DefaultLogFileMaxSize = 10485760;

        // File logging is opt-in; an absent or None level leaves only console logging enabled.
        if (Enum.TryParse<LogLevel>(configuration["Logging:File:LogLevel:Default"], ignoreCase: true, out var fileLogLevel)
            && fileLogLevel != LogLevel.None)
        {
            // Ensure the configured provider root exists before registering the file logger.
            Directory.CreateDirectory(outputDirectory);

            // Configure defaults; Karambolo automatically loads the `Logging:File` section from configuration.
            logging.AddFile(options =>
            {
                options.RootPath = outputDirectory;
                // Preserve explicit file definitions; otherwise use Evelyn's per-run, size-limited default.
                options.Files ??= [new() { Path = defaultLogFilePath }];
                options.MaxFileSize ??= DefaultLogFileMaxSize;
            });
        }

        return logging;
    }
}
