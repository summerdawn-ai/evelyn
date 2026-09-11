using System.CommandLine;
using System.Globalization;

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
    /// <summary>
    /// Entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Exit code.</returns>
    public static int Main(string[] args)
    {
        var rootCommand = new RootCommand("Evelyn dev harness")
        {
            CreateCommand("create-db-raw", "Create the raw Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateRawDbAsync(arguments, cancellationToken)),
            CreateCommand("create-db-derived", "Create the derived Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateDerivedDbAsync(arguments, cancellationToken)),
            CreateCommand("create-db-shared", "Create the shared Evelyn database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateSharedDbAsync(arguments, cancellationToken)),
            CreateCommand("create-db-app", "Create the Evelyn application database and fail if it already exists. Args: [path].",
                static (handler, arguments, cancellationToken) => handler.CreateAppDbAsync(arguments, cancellationToken)),
            CreateCommand("federation-list-grants", "List federation grants without API keys. Args: none.",
                static (handler, arguments, cancellationToken) => handler.ListFederationGrantsAsync(arguments, cancellationToken)),
            CreateCommand("federation-create-grant", "Create a federation grant and print its API key. Args: <name> <policy>.",
                static (handler, arguments, cancellationToken) => handler.CreateFederationGrantAsync(arguments, cancellationToken)),
            CreateCommand("federation-get-grant", "Get a federation grant including its API key. Args: <id>.",
                static (handler, arguments, cancellationToken) => handler.GetFederationGrantAsync(arguments, cancellationToken)),
            CreateCommand("federation-update-grant", "Update a federation grant without rotating its API key. Args: <id> <name> <policy>.",
                static (handler, arguments, cancellationToken) => handler.UpdateFederationGrantAsync(arguments, cancellationToken)),
            CreateCommand("federation-delete-grant", "Delete a federation grant. Args: <id>.",
                static (handler, arguments, cancellationToken) => handler.DeleteFederationGrantAsync(arguments, cancellationToken)),
            CreateCommand("federation-list-peers", "List federation peers without API keys. Args: none.",
                static (handler, arguments, cancellationToken) => handler.ListFederationPeersAsync(arguments, cancellationToken)),
            CreateCommand("federation-create-peer", "Create a federation peer. Args: <name> <endpoint-url> <api-key> [skip-validation].",
                static (handler, arguments, cancellationToken) => handler.CreateFederationPeerAsync(arguments, cancellationToken)),
            CreateCommand("federation-update-peer", "Update a federation peer. Args: <id> <name> <endpoint-url> <api-key> [skip-validation].",
                static (handler, arguments, cancellationToken) => handler.UpdateFederationPeerAsync(arguments, cancellationToken)),
            CreateCommand("federation-delete-peer", "Delete a federation peer. Args: <id>.",
                static (handler, arguments, cancellationToken) => handler.DeleteFederationPeerAsync(arguments, cancellationToken)),
            CreateCommand("import-linkedin", "Import one LinkedIn resource directly into raw.db. Args: <connections|inbox>.",
                static (handler, arguments, cancellationToken) => handler.ImportLinkedInAsync(arguments, cancellationToken)),
            CreateCommand("import-linkedin-resume", "Resume a LinkedIn import from the latest or specified run. Args: <connections|inbox> [resume-run-id].",
                static (handler, arguments, cancellationToken) => handler.ImportLinkedInResumeAsync(arguments, cancellationToken)),
            CreateCommand("import-linkedin-incremental", "Import one LinkedIn inbox incrementally from the latest completed run. Args: <inbox> [from-timestamp-utc].",
                static (handler, arguments, cancellationToken) => handler.ImportLinkedInIncrementalAsync(arguments, cancellationToken)),
            CreateCommand("import-microsoft", "Import one Microsoft resource directly into raw.db. Args: <contacts|email|calendar> [filter] [select] [start-date-time-utc] [end-date-time-utc]. Calendar defaults to a 20-year window ending today UTC when no start/end override is provided.",
                static (handler, arguments, cancellationToken) => handler.ImportMicrosoftAsync(arguments, cancellationToken)),
            CreateCommand("import-microsoft-resume", "Resume a Microsoft import from the latest or specified run. Args: <contacts|email|calendar> [resume-run-id].",
                static (handler, arguments, cancellationToken) => handler.ImportMicrosoftResumeAsync(arguments, cancellationToken)),
            CreateCommand("import-microsoft-incremental", "Import Microsoft data incrementally from the latest completed run. Args: <contacts|email|calendar> [from-timestamp-utc].",
                static (handler, arguments, cancellationToken) => handler.ImportMicrosoftIncrementalAsync(arguments, cancellationToken)),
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
            CreateCommand("assistant", "Send a message to the Evelyn assistant agent and print the response. Args: <question> [conversationId].",
                static (handler, arguments, cancellationToken) => handler.AssistantAsync(arguments, cancellationToken)),
            CreateCommand("run-agent", "Run any configured agent by key against a prompt and print the response. Args: <agent-key> <prompt...>.",
                static (handler, arguments, cancellationToken) => handler.RunAgentAsync(arguments, cancellationToken)),
            CreateCommand("status", "Report status information such as database sizes and refinement queue counts. Args: [refresh-seconds].",
                static (handler, arguments, cancellationToken) => handler.GetStatusAsync(arguments, cancellationToken), disableLogging: true),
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

    private static Command CreateCommand(string name, string description, Func<CommandHandler, string[], CancellationToken, Task> action, bool disableLogging = false)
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

        var noDefaultSettingsOption = new Option<bool>("--no-default-settings")
        {
            Description = "Skip loading embedded default settings.",
            Arity = ArgumentArity.Zero,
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
            noDefaultSettingsOption,
            verboseOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            string[] arguments = parseResult.GetValue(argumentsOption) ?? [];
            string[] settingsFiles = parseResult.GetValue(settingsOption) ?? [];
            bool noDefaultSettings = parseResult.GetValue(noDefaultSettingsOption);
            bool verboseSettings = parseResult.GetValue(verboseOption);

            await using var provider = BuildServiceProvider(settingsFiles, noDefaultSettings, verboseSettings, disableLogging);
            var handler = provider.GetRequiredService<CommandHandler>();

            await action(handler, arguments, cancellationToken);
        });

        return command;
    }

    private static ServiceProvider BuildServiceProvider(string[] settingsFiles, bool noDefaultSettings, bool verboseSettings, bool disableLogging = false)
    {
        var builder = Host.CreateApplicationBuilder();

        builder.Configuration.AddEvelynSettings<AssemblyMarker>(noDefaultSettings, noApplicationDataSettings: false, settingsFiles, verboseSettings);

        if (!disableLogging)
        {
            builder.Logging.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });

            builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

            // File logging is disabled by default. When enabled, each run writes to a new timestamped file under
            // Evelyn's data directory Logs folder; an explicit Logging:File:Files setting overrides that filename.
            string outputDirectory = builder.Configuration["Logging:File:OutputDirectory"]
                ?? Path.Combine(builder.Configuration["Evelyn:DataDirectory"] ?? EvelynOptions.DefaultDataDirectory, "Logs");
            string defaultLogFilePath = $"evelyn-{DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture).Replace(':', '-')}.log";

            builder.Logging.AddFile(options =>
            {
                options.RootPath = outputDirectory;
                options.Files ??= [new() { Path = defaultLogFilePath }];
            });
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
