using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides the entry point for the Evelyn operational CLI.
/// </summary>
public static class Program
{
    /// <summary>
    /// Runs the requested Evelyn command.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        try
        {
            return await Cli.RunAsync<RootCommand>(args);
        }
        catch (Exception ex)
        {
            using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
            var logger = loggerFactory.CreateLogger(typeof(Program).FullName!);
            logger.LogError(ex, "Evelyn command failed.");
            return 1;
        }
    }

    internal sealed class AssemblyMarker;
}
