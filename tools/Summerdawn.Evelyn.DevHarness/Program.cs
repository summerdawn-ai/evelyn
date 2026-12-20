using DotMake.CommandLine;

using Summerdawn.Evelyn.DevHarness.Commands;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Provides the entry point for the Evelyn dev harness.
/// </summary>
public static class Program
{
    /// <summary>
    /// Runs the requested developer command.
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
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    internal sealed class AssemblyMarker;
}
