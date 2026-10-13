using DotMake.CommandLine;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages authentication for Evelyn's hosted API.
/// </summary>
[CliCommand(Name = "auth", Description = "Manage authentication for Evelyn's hosted API", Children = [typeof(ShowCommand), typeof(UpdateCommand)])]
internal sealed class ConfigAuthCommand
{
    /// <summary>
    /// Shows authentication command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "show", Description = "Show hosted API authentication settings")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Runs the configuration command and reports validation errors.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            static (handler, path, cancellationToken) => handler.ShowAuthenticationAsync(path, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update API authentication mode and credentials")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the API authentication mode.
        /// </summary>
        [CliOption(Required = false, Description = "Authentication mode", AllowedValues = ["None", "ApiKey"])]
        public AuthenticationMode? Mode { get; set; }

        /// <summary>
        /// Gets or sets the API key required by ApiKey mode.
        /// </summary>
        [CliOption(Required = false, Description = "API key when mode is ApiKey",
            ValidationPattern = @"\S", ValidationMessage = "Specify a nonempty value.", Group = "ApiKey")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets whether the API key is cleared.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the API key", Group = "ApiKey")]
        public bool ClearApiKey { get; set; }

        /// <summary>
        /// Updates the selected API authentication mode.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateAuthenticationAsync(path, Mode, ApiKey, ClearApiKey, cancellationToken));
    }
}
