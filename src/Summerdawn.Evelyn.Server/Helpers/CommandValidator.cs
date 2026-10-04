using System.CommandLine;
using System.CommandLine.Parsing;

using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides helpers for command validation.
/// </summary>
internal static class CommandValidator
{
    /// <summary>
    /// Adds command validation, reports parser errors, and runs the command after validation succeeds.
    /// </summary>
    internal static async Task<int> ValidateAndRun(CliContext context, Action<CommandResult> validate, Func<CliContext, Task<int>> runAfterValidateAsync)
    {
        var parseResult = context.Result.ParseResult;

        // DotMake has no command-local validator hook, so add this validator and reparse before creating services.
        parseResult.CommandResult.Command.Validators.Add(validate);

        var validatedResult = parseResult.RootCommandResult.Command.Parse(
            parseResult.Tokens.Select(token => token.Value).ToArray(),
            parseResult.Configuration);

        if (validatedResult.Errors.Count > 0)
        {
            // Invoke the failed parse to preserve System.CommandLine's validation output and exit code.
            return await validatedResult.InvokeAsync(new InvocationConfiguration { Output = context.Output, Error = context.Error },
                context.CancellationToken);
        }

        return await runAfterValidateAsync(context);
    }
}
