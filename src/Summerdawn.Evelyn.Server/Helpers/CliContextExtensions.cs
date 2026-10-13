using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Reports command validation failures through the CLI's standard error output.
/// </summary>
internal static class CliContextExtensions
{
    /// <summary>
    /// Adds a validation error and returns the CLI failure exit code without reparsing arguments.
    /// </summary>
    internal static int ReportValidationError(this CliContext context, CommandValidationException exception)
    {
        var result = context.Result.ParseResult;
        result.CommandResult.AddError(exception.Message);
        // Match System.CommandLine's ParseErrorAction: red diagnostics, a blank line, then reset.
        // ParseResult.Errors is fixed before invocation, so adding a late error cannot invoke that renderer.
        bool useColor = !Console.IsErrorRedirected;
        if (useColor)
        {
            Console.ResetColor();
            Console.ForegroundColor = ConsoleColor.Red;
        }

        try
        {
            context.Error.WriteLine(exception.Message);
            context.Error.WriteLine();
        }
        finally
        {
            if (useColor)
            {
                Console.ResetColor();
            }
        }

        return 1;
    }
}
