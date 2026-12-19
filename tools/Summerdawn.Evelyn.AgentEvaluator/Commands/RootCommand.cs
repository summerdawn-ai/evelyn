using DotMake.CommandLine;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

[CliCommand(Description = "Compare Evelyn agents on synthetic scenarios.", ShortFormAutoGenerate = CliNameAutoGenerate.None,
    Children = [typeof(PrepareCommand), typeof(RunCommand), typeof(GradeCommand)])]
internal sealed class RootCommand
{
    public void Run(CliContext context) => context.ShowHelp();
}
