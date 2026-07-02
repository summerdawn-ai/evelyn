using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Provides the entry point for the Evelyn dev harness.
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
            CreateCommand("query", "Send a query to the Evelyn agent and print the response. Args: <question>.",
                static (handler, arguments, cancellationToken) => handler.QueryAsync(arguments, cancellationToken)),
            CreateCommand("run-agent", "Run any configured agent by key against a prompt and print the response. Args: <agent-key> <prompt...>.",
                static (handler, arguments, cancellationToken) => handler.RunAgentAsync(arguments, cancellationToken)),
            CreateCommand("create-db-raw", "Create the raw Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateRawDbAsync(arguments, cancellationToken)),
            CreateCommand("create-db-derived", "Create the derived Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateDerivedDbAsync(arguments, cancellationToken)),
            CreateCommand("create-db-shared", "Create the shared Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateSharedDbAsync(arguments, cancellationToken)),
            CreateCommand("convert", "Run conversion from the raw database into the derived database. Args: none.",
                static (handler, arguments, cancellationToken) => handler.ConvertAsync(arguments, cancellationToken)),
            CreateCommand("convert-microsoft", "Run one Microsoft conversion resource into the derived database. Args: <contacts|email|calendar>.",
                static (handler, arguments, cancellationToken) => handler.ConvertMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("convert-linkedin", "Run one LinkedIn conversion resource into the derived database. Args: <connections|inbox>.",
                static (handler, arguments, cancellationToken) => handler.ConvertLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("enrich-interactions", "Run refinement on derived interactions. Args: none.",
                static (handler, arguments, cancellationToken) => handler.EnrichInteractionsAsync(arguments, cancellationToken)),
            CreateCommand("enrich-interaction", "Run refinement for one derived interaction id. Args: <interaction-id>.",
                static (handler, arguments, cancellationToken) => handler.EnrichInteractionAsync(arguments, cancellationToken)),
            CreateCommand("enrich-contacts", "Run refinement on derived contacts. Args: none.",
                static (handler, arguments, cancellationToken) => handler.EnrichContactsAsync(arguments, cancellationToken)),
            CreateCommand("enrich-contact", "Run refinement for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, cancellationToken) => handler.EnrichContactAsync(arguments, cancellationToken)),
            CreateCommand("deduplicate-contacts", "Run contact deduplication on unresolved derived identities. Args: none.",
                static (handler, arguments, cancellationToken) => handler.DeduplicateContactsAsync(arguments, cancellationToken)),
            CreateCommand("deduplicate-contact", "Run contact deduplication for one unresolved derived identity id. Args: <identity-id>.",
                static (handler, arguments, cancellationToken) => handler.DeduplicateContactAsync(arguments, cancellationToken)),
            CreateCommand("rollup-contacts", "Run contact attribution and contact rollup on eligible contacts. Args: none.",
                static (handler, arguments, cancellationToken) => handler.RollupContactsAsync(arguments, cancellationToken)),
            CreateCommand("attribute-contact", "Run contact attribution for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, cancellationToken) => handler.AttributeContactAsync(arguments, cancellationToken)),
            CreateCommand("rollup-contact", "Run contact rollup for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, cancellationToken) => handler.RollupContactAsync(arguments, cancellationToken)),
            CreateCommand("load-linkedin-profile", "Load one LinkedIn profile through the cache-backed profile client and print the result as JSON. Args: <profile-url>.",
                static (handler, arguments, cancellationToken) => handler.LoadLinkedInProfileAsync(arguments, cancellationToken)),
            CreateCommand("download-linkedin", "Download LinkedIn data. Args: <connections|inbox> [output].",
                static (handler, arguments, cancellationToken) => handler.DownloadLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("download-microsoft", "Download Microsoft Graph data. Args: <contacts|email|calendar> [output] [filter] [select] [start] [end].",
                static (handler, arguments, cancellationToken) => handler.DownloadMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("download-microsoft-incremental", "Download Microsoft Graph data incrementally from the latest completed run. Args: <contacts|email|calendar> [output].",
                static (handler, arguments, cancellationToken) => handler.DownloadMicrosoftIncrementalAsync(arguments, cancellationToken)),
            CreateCommand("download-linkedin-resume", "Resume a LinkedIn download from the latest or specified run. Args: <connections|inbox> [output] [run-name].",
                static (handler, arguments, cancellationToken) => handler.ResumeLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("download-microsoft-resume", "Resume a Microsoft Graph download from the latest or specified run. Args: <contacts|email|calendar> [output] [run-name].",
                static (handler, arguments, cancellationToken) => handler.ResumeMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("import-linkedin", "Import one LinkedIn export resource and latest run by default. Args: <connections|inbox> [export-dir] [run-name].",
                static (handler, arguments, cancellationToken) => handler.ImportLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("import-microsoft", "Import one Microsoft export resource and latest run by default. Args: <contacts|email|calendar> [export-dir] [run-name].",
                static (handler, arguments, cancellationToken) => handler.ImportMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("import-direct-linkedin", "Import one LinkedIn resource directly into raw.db. Args: <connections|inbox> [full|incremental|resume] [resume-run-id] [from-timestamp-utc].",
                static (handler, arguments, cancellationToken) => handler.ImportDirectLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("import-direct-microsoft", "Import one Microsoft resource directly into raw.db. Args: <contacts|email|calendar> [full [filter] [select] [start-utc] [end-utc] | incremental [from-timestamp-utc] | resume [resume-run-id]].",
                static (handler, arguments, cancellationToken) => handler.ImportDirectMicrosoftAsync(arguments, cancellationToken)),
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

    private static Command CreateCommand(string name, string description, Func<CommandHandler, string[], CancellationToken, Task> action)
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

        builder.Configuration.AddJsonResource<AssemblyMarker>("appsettings.json", position: 0);
        if (verbose)
        {
            builder.Configuration.AddJsonResource<AssemblyMarker>("appsettings.Verbose.json", position: 1);
        }

        builder.Configuration
            .AddJsonFile(Path.Combine(EvelynOptions.DefaultDataDirectory, "appsettings.json"), optional: true, position: verbose ? 2 : 1)
            .AddJsonFiles(settingsFiles);

        builder.Logging.AddConsole(options =>
        {
            options.LogToStandardErrorThreshold = LogLevel.Trace;
        });
        builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

        builder.Services.AddEvelynServices(builder.Configuration);
        builder.Services.AddTransient<CommandHandler>();

        return builder.Services.BuildServiceProvider();
    }

    private sealed class AssemblyMarker
    {
    }
}
