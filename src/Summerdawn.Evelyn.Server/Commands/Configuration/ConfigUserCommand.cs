using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages the local user's identity configuration.
/// </summary>
[CliCommand(Name = "user", Description = "Manage the local user's identity configuration.", Children = [typeof(UpdateCommand)])]
internal sealed class ConfigUserCommand
{
    /// <summary>
    /// Shows user configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Replaces supplied local user identity arrays.
    /// </summary>
    [CliCommand(Name = "update", Description = "Replace supplied local user identity arrays.")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the replacement email address patterns.
        /// </summary>
        [CliOption(Required = false, AllowMultipleArgumentsPerToken = true, Description = "Email address patterns to replace the current array.")]
        public string[]? EmailAddresses { get; set; }

        /// <summary>
        /// Gets or sets the replacement user names.
        /// </summary>
        [CliOption(Required = false, AllowMultipleArgumentsPerToken = true, Description = "Names to replace the current array.")]
        public string[]? Names { get; set; }

        /// <summary>
        /// Gets or sets the replacement profile URLs.
        /// </summary>
        [CliOption(Required = false, AllowMultipleArgumentsPerToken = true, Description = "Profile URLs to replace the current array.")]
        public string[]? ProfileUrls { get; set; }

        /// <summary>
        /// Updates the supplied identity arrays.
        /// </summary>
        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateUserAsync(path, EmailAddresses, Names, ProfileUrls, cancellationToken));
    }
}
