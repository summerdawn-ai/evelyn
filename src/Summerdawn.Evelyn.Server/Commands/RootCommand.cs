using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Defines the user-facing Evelyn command hierarchy.
/// </summary>
[CliCommand(
    Description = "Run and operate Evelyn.",
    ShortFormAutoGenerate = CliNameAutoGenerate.None,
    Children = [typeof(InitCommand), typeof(ServeCommand), typeof(ConfigCommand), typeof(HealthCommand),
        typeof(AskCommand)])]
internal sealed class RootCommand
{
    /// <summary>
    /// Shows root command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();
}
