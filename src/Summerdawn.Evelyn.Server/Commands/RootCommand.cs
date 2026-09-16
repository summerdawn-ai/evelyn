using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Defines the user-facing Evelyn command hierarchy.
/// </summary>
[CliCommand(
    Description = "Run and operate Evelyn.",
    ShortFormAutoGenerate = CliNameAutoGenerate.None,
    Children = new[] { typeof(InitCommand), typeof(ServeCommand) })]
internal sealed class RootCommand
{
    /// <summary>
    /// Shows root command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();
}
