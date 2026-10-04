using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages persisted Evelyn configuration.
/// </summary>
[CliCommand(Name = "config", Description = "Manage persisted Evelyn configuration.",
    Children = [typeof(ConfigAuthCommand), typeof(ConfigProviderCommand), typeof(ConfigAgentCommand), typeof(ConfigConnectorCommand), typeof(ConfigUserCommand)])]
internal sealed class ConfigCommand
{
    /// <summary>
    /// Shows configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();
}
