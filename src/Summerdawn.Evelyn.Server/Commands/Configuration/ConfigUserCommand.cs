using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages the local user's identity configuration.
/// </summary>
[CliCommand(Name = "user", Description = "Manage the local user's identity configuration.", Children = [typeof(ShowCommand), typeof(UpdateCommand)])]
internal sealed class ConfigUserCommand
{
    /// <summary>
    /// Shows user configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    /// <summary>
    /// Shows persisted local user identity configuration.
    /// </summary>
    [CliCommand(Name = "show", Description = "Show local user identity configuration.")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ShowUserAsync(path, cancellationToken));
    }

    /// <summary>
    /// Replaces supplied local user identity arrays.
    /// </summary>
    [CliCommand(Name = "update", Description = "Replace supplied local user identity arrays.")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the replacement email address patterns.
        /// </summary>
        [CliOption(Required = false, Description = "Email address patterns to replace the current array.", AllowMultipleArgumentsPerToken = true,
            Arity = CliArgumentArity.OneOrMore)]
        public string[] EmailAddresses { get; set; } = [];

        /// <summary>
        /// Gets or sets the replacement user names.
        /// </summary>
        [CliOption(Required = false, Description = "Names to replace the current array.", AllowMultipleArgumentsPerToken = true,
            Arity = CliArgumentArity.OneOrMore)]
        public string[] Names { get; set; } = [];

        /// <summary>
        /// Gets or sets the replacement profile URLs.
        /// </summary>
        [CliOption(Required = false, Description = "Profile URLs to replace the current array.", AllowMultipleArgumentsPerToken = true,
            Arity = CliArgumentArity.OneOrMore)]
        public string[] ProfileUrls { get; set; } = [];

        /// <summary>
        /// Updates the supplied identity arrays.
        /// </summary>
        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateUserAsync(path, EmailAddresses, Names, ProfileUrls, cancellationToken));
    }
}
