using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Serves the Evelyn API and/or dashboard.
/// </summary>
[CliCommand(Name = "serve", Description = "Serve the Evelyn API and/or dashboard")]
internal sealed class ServeCommand : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the HTTP listening port.
    /// </summary>
    [CliOption(Required = false, Description = "Port to listen on [default: start at 5002 and try subsequent ports]")]
    public int? Port { get; set; }

    /// <summary>
    /// Runs the Evelyn API and dashboard together.
    /// </summary>
    public Task RunAsync(CliContext context) =>
        ServeCommandHandler.ServeAsync(ServerFeatures.All, Port, apiBaseUrl: null, Settings, NoDefaultSettings, Verbose, context.CancellationToken);

    /// <summary>
    /// Runs the Evelyn API.
    /// </summary>
    [CliCommand(Name = "api", Description = "Serve only the API")]
    internal sealed class ApiCommand() : CommandBase(ServerFeatures.Api)
    {
        public Task RunAsync(CliContext context) => RunAsync(context, null);
    }

    /// <summary>
    /// Runs the Evelyn dashboard.
    /// </summary>
    [CliCommand(Name = "dashboard", Description = "Serve only the dashboard")]
    internal sealed class DashboardCommand() : CommandBase(ServerFeatures.Dashboard)
    {
        /// <summary>
        /// Gets or sets the separately hosted API base URL.
        /// </summary>
        [CliOption(Required = true, Description = "Base URL of the API when the dashboard runs separately", Name = "api",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string ApiBaseUrl { get; set; } = null!;

        public Task RunAsync(CliContext context) => RunAsync(context, ApiBaseUrl);
    }

    /// <summary>
    /// Provides port configuration and execution for Server serve commands.
    /// </summary>
    internal abstract class CommandBase(ServerFeatures features) : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the HTTP listening port.
        /// </summary>
        [CliOption(Required = false, Description = "Port to listen on [default: start at 5002 and try subsequent ports]")]
        public int? Port { get; set; }

        /// <summary>
        /// Builds and runs the selected web surfaces until cancellation.
        /// </summary>
        protected Task RunAsync(CliContext context, string? apiBaseUrl) =>
            ServeCommandHandler.ServeAsync(features, Port, apiBaseUrl, Settings, NoDefaultSettings, Verbose, context.CancellationToken);
    }
}
