using System.CommandLine.Parsing;

using DotMake.CommandLine;

using Summerdawn.Evelyn.Configuration;

using static Summerdawn.Evelyn.Server.CommandValidator;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages authentication for Evelyn's hosted API.
/// </summary>
[CliCommand(Name = "auth", Description = "Manage authentication for Evelyn's hosted API.", Children = [typeof(ShowCommand), typeof(UpdateCommand)])]
internal sealed class ConfigAuthCommand
{
    /// <summary>
    /// Shows authentication command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "show", Description = "Show hosted API authentication settings.")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ShowAuthenticationAsync(path, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update API authentication mode and credentials.")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the API authentication mode.
        /// </summary>
        [CliOption(Required = true, Description = "Authentication mode.",
            AllowedValues = ["None", "ApiKey"])]
        public string Mode { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the API key required by ApiKey mode.
        /// </summary>
        [CliOption(Required = false, Description = "API key when mode is ApiKey.")]
        public string? ApiKey { get; set; }

        /// <summary>
        /// Updates the selected API authentication mode.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            var mode = string.Equals(Mode, "ApiKey", StringComparison.OrdinalIgnoreCase) ? AuthenticationMode.ApiKey : AuthenticationMode.None;
            await RunAsync(context, (handler, path, cancellationToken) => handler.UpdateAuthenticationAsync(path, mode, ApiKey, cancellationToken));
            return 0;
        }

        /// <summary>
        /// Reports invalid combinations through the parser's standard validation errors.
        /// </summary>
        private static void Validate(CommandResult result)
        {
            string? mode = result.GetValue<string>("--mode");
            string? apiKey = result.GetValue<string>("--api-key");
            if (string.Equals(mode, "ApiKey", StringComparison.OrdinalIgnoreCase) && apiKey is null)
            {
                result.AddError("Specify --api-key when --mode is ApiKey.");
            }
            else if (string.Equals(mode, "None", StringComparison.OrdinalIgnoreCase) && apiKey is not null)
            {
                result.AddError("Do not specify --api-key when --mode is None.");
            }
        }
    }
}
