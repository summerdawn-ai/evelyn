using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Groups the long-running Evelyn host commands.
/// </summary>
[CliCommand(Name = "serve", Description = "Serve one or more long-running Evelyn services.")]
internal sealed class ServeCommand
{
    /// <summary>
    /// Shows serve command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Runs the Evelyn API.
    /// </summary>
    [CliCommand(Name = "api", Description = "Run the REST, AG-UI, A2A, and MCP API host.")]
    internal sealed class ApiCommand() : ServeCommandBase(ServerFeatures.Api)
    {
        public Task RunAsync(CliContext context) => RunAsync(context, null);
    }

    /// <summary>
    /// Runs the Evelyn dashboard.
    /// </summary>
    [CliCommand(Name = "dashboard", Description = "Run the dashboard static web host.")]
    internal sealed class DashboardCommand() : ServeCommandBase(ServerFeatures.Dashboard)
    {
        [CliOption(Name = "api", Description = "Base URL of the API when the dashboard runs separately.", Required = true)]
        public string ApiBaseUrl { get; set; } = null!;

        public Task RunAsync(CliContext context) => RunAsync(context, ApiBaseUrl);
    }

    /// <summary>
    /// Runs the Evelyn API and dashboard together.
    /// </summary>
    [CliCommand(Name = "all", Description = "Run the API and dashboard on one web host.")]
    internal sealed class AllCommand() : ServeCommandBase(ServerFeatures.All)
    {
        public Task RunAsync(CliContext context) => RunAsync(context, null);
    }
}
