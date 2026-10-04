using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides the entry point for the Evelyn operational CLI.
/// </summary>
public static class Program
{
    /// <summary>
    /// Specifies the shared CLI process-termination and web-host shutdown timeout in seconds.
    /// </summary>
    internal const int ShutdownTimeoutSeconds = 10;

    private static readonly CliSettings ShutdownSettings = new()
    {
        ProcessTerminationTimeout = TimeSpan.FromSeconds(ShutdownTimeoutSeconds),
    };

    /// <summary>
    /// Runs the requested Evelyn command.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        try
        {
            return await Cli.RunAsync<RootCommand>(args, ShutdownSettings);
        }
        catch (Exception ex)
        {
            using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
            var logger = loggerFactory.CreateLogger(typeof(Program).FullName!);

            if (ex is OperationCanceledException)
            {
                // Report cancellation without the failure log and stack trace used for other command exceptions.
                logger.LogInformation("Execution is stopping.");
                return 0;
            }

            logger.LogError(ex, "Execution failed.");
            return 1;
        }
    }

    internal sealed class AssemblyMarker;
}
