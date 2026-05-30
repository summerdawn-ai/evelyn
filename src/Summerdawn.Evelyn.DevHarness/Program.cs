using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Entry point for the Evelyn dev harness.
/// </summary>
public static class Program
{
    private static readonly Option<string[]> ArgumentsOption = new("--arguments")
    {
        Description = "Command arguments",
        Arity = ArgumentArity.ZeroOrMore,
        AllowMultipleArgumentsPerToken = true,
    };

    private static readonly Option<string[]> SettingsOption = new("--settings")
    {
        Description = "Additional settings files",
        Arity = ArgumentArity.ZeroOrMore,
        AllowMultipleArgumentsPerToken = true,
    };

    private static readonly Option<bool> VerboseOption = new("--verbose")
    {
        Description = "Enable verbose logging",
        Arity = ArgumentArity.Zero,
    };

    /// <summary>
    /// Entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        var rootCommand = new RootCommand("Evelyn dev harness")
        {
            SettingsOption,
            VerboseOption,
            CreateCommand("query", "Send a query to the Evelyn agent and print the response. Usage: query --arguments <input>", static (handler, arguments, cancellationToken) => handler.QueryAsync(arguments, cancellationToken)),
            IngestCommands.BuildDownloadLinkedIn(SettingsOption),
            IngestCommands.BuildDownloadMicrosoft(SettingsOption),
            IngestCommands.BuildImportLinkedIn(),
            IngestCommands.BuildImportMicrosoft(),
        };

        try
        {
            return rootCommand.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static Command CreateCommand(
        string name,
        string description,
        Func<CommandHandler, string[], CancellationToken, Task> action)
    {
        var command = new Command(name, description)
        {
            ArgumentsOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            string[] arguments = parseResult.GetValue(ArgumentsOption) ?? [];
            string[] settingsFiles = parseResult.GetValue(SettingsOption) ?? [];
            bool verbose = parseResult.GetValue(VerboseOption);

            await using var provider = BuildServiceProvider(settingsFiles, verbose);
            var handler = provider.GetRequiredService<CommandHandler>();

            await action(handler, arguments, cancellationToken);
        });

        return command;
    }

    private static ServiceProvider BuildServiceProvider(string[] settingsFiles, bool verbose)
    {
        var builder = Host.CreateApplicationBuilder();

        // Load embedded defaults at position 0, then any --settings files on top.
        builder.Configuration.AddEvelynHarnessSettings(settingsFiles);

        builder.Logging.AddConsole(options =>
        {
            options.LogToStandardErrorThreshold = LogLevel.Trace;
        });
        builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

        if (verbose)
        {
            builder.Logging.SetMinimumLevel(LogLevel.Trace);
        }

        builder.Services.AddEvelynServices(builder.Configuration);
        builder.Services.AddTransient<CommandHandler>();

        return builder.Services.BuildServiceProvider();
    }
}
