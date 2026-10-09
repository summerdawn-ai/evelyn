using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Removes a locally cached connector login.
/// </summary>
[CliCommand(Name = "logout", Description = "Remove a local connector login.", Children = [typeof(ConnectorCommand)])]
internal sealed class LogoutCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Removes a named connector's local session.
    /// </summary>
    [CliCommand(Name = "connector", Description = "Remove a configured connector's local login without revoking consent.")]
    internal sealed class ConnectorCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to sign out of.
        /// </summary>
        [CliArgument(Required = true, Description = "Connector name: Microsoft. Other connectors do not support logout yet.")]
        public string ConnectorName { get; set; } = string.Empty;

        public async Task RunAsync(CliContext context)
        {
            await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            await provider.GetRequiredService<LoginLogoutCommandHandler>().LogoutAsync(ConnectorName, context.CancellationToken);
        }
    }
}
