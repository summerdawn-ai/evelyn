using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles login for connectors and model providers.
/// </summary>
[CliCommand(Name = "login", Description = "Sign in to a connector or model provider", Children = [typeof(ConnectorCommand), typeof(ProviderCommand)])]
internal sealed class LoginCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Signs in to a named connector.
    /// </summary>
    [CliCommand(Name = "connector", Description = "Sign in to a configured connector")]
    internal sealed class ConnectorCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to sign in to.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured connector name", AllowedValues = ["Microsoft", "LinkedIn"])]
        public string ConnectorName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether login uses device code instead of the default browser and localhost callback.
        /// </summary>
        [CliOption(Required = false, Description = "Use device-code login for headless installations (Microsoft only)")]
        public bool DeviceCode { get; set; }

        /// <summary>
        /// Gets or sets whether the saved session uses unencrypted database storage.
        /// </summary>
        [CliOption(Required = false, Description = "Store the session unencrypted in the application database for headless deployments without OS-protected storage")]
        public bool Unencrypted { get; set; }

        public async Task RunAsync(CliContext context)
        {
            await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            await provider.GetRequiredService<LoginLogoutCommandHandler>().LoginConnectorAsync(ConnectorName, DeviceCode, Unencrypted, context.CancellationToken);
        }
    }

    /// <summary>
    /// Authorizes a named Responses provider to use the owner's ChatGPT plan.
    /// </summary>
    [CliCommand(Name = "provider", Description = "Sign in with ChatGPT for a configured Responses provider")]
    internal sealed class ProviderCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the provider name.
        /// </summary>
        [CliArgument(Required = true, Description = "Name of the provider configured for Sign in with ChatGPT")]
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether the saved session uses unencrypted database storage.
        /// </summary>
        [CliOption(Required = false, Description = "Store the session unencrypted in the application database for headless deployments without OS-protected storage")]
        public bool Unencrypted { get; set; }

        /// <summary>
        /// Starts browser sign-in for the selected provider and reports configuration errors.
        /// </summary>
        public async Task<int> RunAsync(CliContext context)
        {
            try
            {
                await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
                await provider.GetRequiredService<LoginLogoutCommandHandler>().LoginProviderAsync(ProviderName, Unencrypted, context.CancellationToken);
                return 0;
            }
            catch (CommandValidationException exception)
            {
                return context.ReportValidationError(exception);
            }
        }
    }
}
