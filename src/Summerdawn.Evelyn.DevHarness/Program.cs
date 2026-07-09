using System.CommandLine;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Provides the entry point for the Evelyn dev harness.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>
    /// Entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        var jsonOption = new Option<bool>("--json")
        {
            Description = "Output the result as JSON instead of human-readable text.",
            Arity = ArgumentArity.Zero,
        };

        var rootCommand = new RootCommand("Evelyn dev harness")
        {
            CreateCommand("create-db-raw", "Create the raw Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, useJson, cancellationToken) => handler.CreateRawDbAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("create-db-derived", "Create the derived Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, useJson, cancellationToken) => handler.CreateDerivedDbAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("create-db-shared", "Create the shared Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, useJson, cancellationToken) => handler.CreateSharedDbAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-linkedin", "Import one LinkedIn resource directly into raw.db. Args: <connections|inbox>.",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportLinkedInAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-linkedin-resume", "Resume a LinkedIn import from the latest or specified run. Args: <connections|inbox> [resume-run-id].",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportLinkedInResumeAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-linkedin-incremental", "Import one LinkedIn inbox incrementally from the latest completed run. Args: <inbox> [from-timestamp-utc].",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportLinkedInIncrementalAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-microsoft", "Import one Microsoft resource directly into raw.db. Args: <contacts|email|calendar> [filter] [select] [start-date-time-utc] [end-date-time-utc]. Calendar defaults to a 20-year window ending today UTC when no start/end override is provided.",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportMicrosoftAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-microsoft-resume", "Resume a Microsoft import from the latest or specified run. Args: <contacts|email|calendar> [resume-run-id].",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportMicrosoftResumeAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("import-microsoft-incremental", "Import Microsoft data incrementally from the latest completed run. Args: <contacts|email|calendar> [from-timestamp-utc].",
                static (handler, arguments, useJson, cancellationToken) => handler.ImportMicrosoftIncrementalAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("convert", "Run conversion from the raw database into the derived database. Args: none.",
                static (handler, arguments, useJson, cancellationToken) => handler.ConvertAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("convert-microsoft", "Run one Microsoft conversion resource into the derived database. Args: <contacts|email|calendar>.",
                static (handler, arguments, useJson, cancellationToken) => handler.ConvertMicrosoftAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("convert-linkedin", "Run one LinkedIn conversion resource into the derived database. Args: <connections|inbox>.",
                static (handler, arguments, useJson, cancellationToken) => handler.ConvertLinkedInAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("enrich-interactions", "Run refinement on derived interactions. Args: none.",
                static (handler, arguments, useJson, cancellationToken) => handler.EnrichInteractionsAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("enrich-interaction", "Run refinement for one derived interaction id. Args: <interaction-id>.",
                static (handler, arguments, useJson, cancellationToken) => handler.EnrichInteractionAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("enrich-contacts", "Run refinement on derived contacts. Args: none.",
                static (handler, arguments, useJson, cancellationToken) => handler.EnrichContactsAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("enrich-contact", "Run refinement for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, useJson, cancellationToken) => handler.EnrichContactAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("deduplicate-contacts", "Run contact deduplication on unresolved derived identities. Args: none.",
                static (handler, arguments, useJson, cancellationToken) => handler.DeduplicateContactsAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("deduplicate-contact", "Run contact deduplication for one unresolved derived identity id. Args: <identity-id>.",
                static (handler, arguments, useJson, cancellationToken) => handler.DeduplicateContactAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("rollup-contacts", "Run contact attribution and contact rollup on eligible contacts. Args: none.",
                static (handler, arguments, useJson, cancellationToken) => handler.RollupContactsAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("attribute-contact", "Run contact attribution for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, useJson, cancellationToken) => handler.AttributeContactAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("rollup-contact", "Run contact rollup for one derived contact id. Args: <contact-id>.",
                static (handler, arguments, useJson, cancellationToken) => handler.RollupContactAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("load-linkedin-profile", "Load one LinkedIn profile through the cache-backed profile client and print the result as JSON. Args: <profile-url>.",
                static (handler, arguments, useJson, cancellationToken) => handler.LoadLinkedInProfileAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("query", "Send a query to the Evelyn agent and print the response. Args: <question> [conversationId].",
                static (handler, arguments, useJson, cancellationToken) => handler.QueryAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("run-agent", "Run any configured agent by key against a prompt and print the response. Args: <agent-key> <prompt...>.",
                static (handler, arguments, useJson, cancellationToken) => handler.RunAgentAsync(arguments, useJson, cancellationToken), jsonOption),
            CreateCommand("status", "Report status information such as database sizes and refinement queue counts. Args: [refresh-seconds].",
                static (handler, arguments, useJson, cancellationToken) => handler.GetStatusAsync(arguments, useJson, cancellationToken), jsonOption, disableLogging: true),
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

    private static Command CreateCommand(string name, string description,
        Func<CommandHandler, string[], bool, CancellationToken, Task<CommandResultBase>> action,
        Option<bool> jsonOption, bool disableLogging = false)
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
            jsonOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            string[] arguments = parseResult.GetValue(argumentsOption) ?? [];
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            bool verbose = parseResult.GetValue(verboseOption);
            bool useJson = parseResult.GetValue(jsonOption);

            await using var provider = BuildServiceProvider(settingsFiles, verbose, disableLogging);
            var handler = provider.GetRequiredService<CommandHandler>();

            var result = await action(handler, arguments, useJson, cancellationToken);
            if (useJson)
            {
                Console.WriteLine(result.ToJsonString(JsonOptions));
            }
            else
            {
                foreach (string line in result.ToDisplayLines())
                {
                    Console.WriteLine(line);
                }
            }
        });

        return command;
    }

    private static ServiceProvider BuildServiceProvider(string[] settingsFiles, bool verbose, bool disableLogging = false)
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

        if (!disableLogging)
        {
            builder.Logging.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });
            builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
        }
        else
        {
            builder.Logging.AddFilter<ConsoleLoggerProvider>(null, LogLevel.None);
        }

        builder.Services.AddEvelynServices(builder.Configuration);
        builder.Services.AddTransient<CommandHandler>();

        return builder.Services.BuildServiceProvider();
    }

    private sealed class AssemblyMarker
    {
    }
}
