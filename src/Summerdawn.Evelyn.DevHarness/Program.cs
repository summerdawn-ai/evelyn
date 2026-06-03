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
    /// <summary>
    /// Entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        var rootCommand = new RootCommand("Evelyn dev harness")
        {
            CreateCommand("query", "Send a query to the Evelyn agent and print the response.", static (handler, arguments, cancellationToken) => handler.QueryAsync(arguments, cancellationToken)),
            CreateCommand("init-db", "Create and migrate the clean Evelyn database.", static (handler, arguments, cancellationToken) => handler.InitDbAsync(cancellationToken)),
            CreateCommand("init-derived-db", "Create and migrate the derived Evelyn database.", static (handler, arguments, cancellationToken) => handler.InitDerivedDbAsync(cancellationToken)),
            CreateCommand("init-shared-db", "Create and migrate the shared Evelyn database.", static (handler, arguments, cancellationToken) => handler.InitSharedDbAsync(cancellationToken)),
            CreateCommand("convert-derived", "Run stage-two conversion from the raw database into the derived database.", static (handler, arguments, cancellationToken) => handler.ConvertDerivedAsync(arguments, cancellationToken)),
            CreateCommand("enrich-derived", "Run stage-three enrichment on derived interactions and contacts.", static (handler, arguments, cancellationToken) => handler.EnrichDerivedAsync(arguments, cancellationToken)),
            CreateCommand("download-linkedin", "Download LinkedIn data.", static (handler, arguments, cancellationToken) => handler.DownloadLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("download-microsoft", "Download Microsoft Graph data.", static (handler, arguments, cancellationToken) => handler.DownloadMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("import-linkedin", "Import LinkedIn export data.", static (handler, arguments, cancellationToken) => handler.ImportLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("import-microsoft", "Import Microsoft export data.", static (handler, arguments, cancellationToken) => handler.ImportMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("build-enrichment", "Rebuild deterministic clean enrichment data from the raw database.", static (handler, arguments, cancellationToken) => handler.BuildEnrichmentAsync(arguments, cancellationToken)),
            CreateCommand("enrich-interactions", "Run LLM interaction enrichment.", static (handler, arguments, cancellationToken) => handler.EnrichInteractionsAsync(arguments, cancellationToken)),
            CreateCommand("enrich-linkedin-profiles", "Fetch public LinkedIn profile data into the clean database.", static (handler, arguments, cancellationToken) => handler.EnrichLinkedInProfilesAsync(arguments, cancellationToken)),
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
        var argumentsOption = new Option<string[]>("--arguments")
        {
            Description = "Raw command arguments.",
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = true,
        };

        var settingsOption = new Option<string[]>("--settings")
        {
            Description = "Additional settings files.",
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = true,
        };

        var verboseOption = new Option<bool>("--verbose")
        {
            Description = "Enable verbose logging.",
            Arity = ArgumentArity.Zero,
        };

        var command = new Command(name, description)
        {
            argumentsOption,
            settingsOption,
            verboseOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            string[] arguments = parseResult.GetValue(argumentsOption) ?? [];
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            bool verbose = parseResult.GetValue(verboseOption);

            await using var provider = BuildServiceProvider(settingsFiles, verbose);
            var handler = provider.GetRequiredService<CommandHandler>();

            await action(handler, arguments, cancellationToken);
        });

        return command;
    }

    private static ServiceProvider BuildServiceProvider(string[] settingsFiles, bool verbose)
    {
        var builder = Host.CreateApplicationBuilder();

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
