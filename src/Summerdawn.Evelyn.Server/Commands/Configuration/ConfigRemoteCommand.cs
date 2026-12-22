using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages the remote Evelyn instance used by ask --remote.
/// </summary>
[CliCommand(Name = "remote", Description = "Manage the remote Evelyn instance used by ask --remote",
    Children = [typeof(ShowCommand), typeof(UpdateCommand)])]
internal sealed class ConfigRemoteCommand
{
    /// <summary>
    /// Shows remote configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "show", Description = "Show remote settings with secrets redacted")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Shows the saved remote settings.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            static (handler, path, cancellationToken) => handler.ShowRemoteAsync(path, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Configure the remote A2A endpoint and credential")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the remote A2A endpoint.
        /// </summary>
        [CliOption(Required = false, Description = "Full A2A endpoint URL [example: https://evelyn.example/api/a2a]", Group = "Endpoint")]
        public string? Endpoint { get; set; }

        /// <summary>
        /// Gets or sets whether to clear the remote endpoint.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the remote endpoint", Group = "Endpoint")]
        public bool ClearEndpoint { get; set; }

        /// <summary>
        /// Gets or sets the replacement remote credential properties.
        /// </summary>
        [CliOption(Required = false, Description = "Replace the remote credential with KEY=VALUE entries [example: --credential Type=None]",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore, Group = "Credential")]
        public string[] Credential { get; set; } = [];

        /// <summary>
        /// Gets or sets whether to clear the remote credential.
        /// </summary>
        [CliOption(Required = false, Description = "Clear the remote credential", Group = "Credential")]
        public bool ClearCredential { get; set; }

        /// <summary>
        /// Creates or updates the remote settings.
        /// </summary>
        public Task<int> RunAsync(CliContext context) => RunAsync(context,
            (handler, path, cancellationToken) => handler.UpdateRemoteAsync(path, Endpoint, ClearEndpoint, Credential, ClearCredential, cancellationToken));
    }
}
