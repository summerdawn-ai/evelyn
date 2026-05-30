using Summerdawn.Evelyn.Services;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Executes Evelyn dev harness commands.
/// </summary>
internal sealed class CommandHandler(QueryService queryService)
{
    /// <summary>
    /// Sends a query to the Evelyn agent and prints the response.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task QueryAsync(string[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string input = arguments[0];
        string response = await queryService.AskAsync(input);

        Console.WriteLine(response);
    }
}
