using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Serves the Evelyn API and/or dashboard.
/// </summary>
[CliCommand(Name = "serve", Description = "Serve the Evelyn API and/or dashboard.")]
internal sealed class ServeCommand() : ServeCommandBase(ServerFeatures.All)
{
    /// <summary>
    /// Runs the Evelyn API and dashboard together.
    /// </summary>
    public Task RunAsync(CliContext context) => RunAsync(context, null);

    /// <summary>
    /// Runs the Evelyn API.
    /// </summary>
    [CliCommand(Name = "api", Description = "Serve only the API.")]
    internal sealed class ApiCommand() : ServeCommandBase(ServerFeatures.Api)
    {
        public Task RunAsync(CliContext context) => RunAsync(context, null);
    }

    /// <summary>
    /// Runs the Evelyn dashboard.
    /// </summary>
    [CliCommand(Name = "dashboard", Description = "Serve only the dashboard.")]
    internal sealed class DashboardCommand() : ServeCommandBase(ServerFeatures.Dashboard)
    {
        [CliOption(Name = "api", Description = "Base URL of the API when the dashboard runs separately.", Required = true)]
        public string ApiBaseUrl { get; set; } = null!;

        public Task RunAsync(CliContext context) => RunAsync(context, ApiBaseUrl);
    }

}
