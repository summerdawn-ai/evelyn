using DotMake.CommandLine;

using Summerdawn.Evelyn.AgentEvaluator.Commands;

namespace Summerdawn.Evelyn.AgentEvaluator;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            return await Cli.RunAsync<RootCommand>(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
