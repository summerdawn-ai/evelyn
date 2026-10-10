using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Starts an explicit connector login.
/// </summary>
[CliCommand(Name = "login", Description = "Sign in to a connector.", Children = [typeof(ConnectorCommand)])]
internal sealed class LoginCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Signs in to a named connector.
    /// </summary>
    [CliCommand(Name = "connector", Description = "Sign in to a configured connector.")]
    internal sealed class ConnectorCommand : ServerCommandBase
    {
        /// <summary>
        /// Gets or sets the connector to sign in to.
        /// </summary>
        [CliArgument(Required = true, Description = "Connector name: Microsoft. Other connectors do not support login yet.")]
        public string ConnectorName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether login uses device code instead of the default browser and localhost callback.
        /// </summary>
        [CliOption(Required = false, Description = "Use device-code login for headless installations instead of opening a browser with a localhost callback.")]
        public bool DeviceCode { get; set; }

        /// <summary>
        /// Gets or sets whether the saved session uses unencrypted database storage.
        /// </summary>
        [CliOption(Required = false, Description = "Store the login unencrypted in the application database for headless deployments without OS-protected storage.")]
        public bool Unencrypted { get; set; }

        public async Task RunAsync(CliContext context)
        {
            await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            await provider.GetRequiredService<LoginLogoutCommandHandler>().LoginAsync(ConnectorName, DeviceCode, Unencrypted, context.CancellationToken);
        }
    }
}
