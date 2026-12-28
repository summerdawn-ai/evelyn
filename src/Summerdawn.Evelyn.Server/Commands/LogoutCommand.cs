using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles logout for connectors and model providers.
/// </summary>
[CliCommand(Name = "logout", Description = "Sign out of a connector or model provider", Children = [typeof(ConnectorCommand), typeof(ProviderCommand)])]
internal sealed class LogoutCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Removes a named connector's local session.
    /// </summary>
    [CliCommand(Name = "connector", Description = "Remove a configured connector's local login without revoking consent")]
    internal sealed class ConnectorCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to sign out of.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured connector name", AllowedValues = ["Microsoft", "LinkedIn"])]
        public string ConnectorName { get; set; } = string.Empty;

        public async Task RunAsync(CliContext context)
        {
            await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            await provider.GetRequiredService<LoginLogoutCommandHandler>().LogoutConnectorAsync(ConnectorName, context.CancellationToken);
        }
    }

    /// <summary>
    /// Removes the selected provider's ChatGPT session and optionally its local registration.
    /// </summary>
    [CliCommand(Name = "provider", Description = "Sign out of ChatGPT for a configured Responses provider")]
    internal sealed class ProviderCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name.
        /// </summary>
        [CliArgument(Required = true, Description = "Name of the provider configured for Sign in with ChatGPT")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether to forget the local registration as well as the tokens.
        /// </summary>
        [CliOption(Required = false, Description = "Forget the local ChatGPT registration so you can sign in with a different account")]
        public bool Clear { get; set; }

        /// <summary>
        /// Signs the selected provider out of ChatGPT and reports configuration errors.
        /// </summary>
        public async Task<int> RunAsync(CliContext context)
        {
            try
            {
                await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
                await provider.GetRequiredService<LoginLogoutCommandHandler>().LogoutProviderAsync(ProviderName, Clear, context.CancellationToken);
                return 0;
            }
            catch (CommandValidationException exception)
            {
                return context.ReportValidationError(exception);
            }
        }
    }
}
