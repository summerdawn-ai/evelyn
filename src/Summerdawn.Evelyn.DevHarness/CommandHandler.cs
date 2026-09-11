using System.Globalization;
using System.Text.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Conversion;
using Summerdawn.Evelyn.Pipeline.Import;

using static Summerdawn.Evelyn.DevHarness.ConsoleHelper;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Executes Evelyn dev harness commands.
/// </summary>
internal sealed class CommandHandler(IServiceProvider services)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };
    private static readonly JsonSerializerOptions CompactJsonOptions = new(JsonOptions)
    {
        WriteIndented = false,
    };

    /// <summary>
    /// Creates the raw Evelyn database.
    /// </summary>
    /// <param name="arguments">Optional positional arguments for the command.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task CreateRawDbAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("raw.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, typeof(SqliteEvelynRawRepository).Namespace!, cancellationToken);
        Console.WriteLine($"Raw database created at: {path}");
    }

    /// <summary>
    /// Creates the derived Evelyn database.
    /// </summary>
    /// <param name="arguments">Optional positional arguments for the command.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task CreateDerivedDbAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("derived.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.Derived", cancellationToken);
        Console.WriteLine($"Derived database created at: {path}");
    }

    /// <summary>
    /// Creates the shared Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task CreateSharedDbAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("shared.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.Shared", cancellationToken);
        Console.WriteLine($"Shared database created at: {path}");
    }

    /// <summary>
    /// Creates the Evelyn application database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task CreateAppDbAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("app.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.App", cancellationToken);
        Console.WriteLine($"Application database created at: {path}");
    }

    /// <summary>
    /// Lists federation grants without API keys.
    /// </summary>
    public async Task ListFederationGrantsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        EnsureNoArguments(arguments);
        var grants = await services.GetRequiredService<FederationService>().ListGrantsAsync(cancellationToken);
        WriteJson(grants);
    }

    /// <summary>
    /// Creates a federation grant and prints its administrator details.
    /// </summary>
    public async Task CreateFederationGrantAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var request = new CreateFederationGrantRequest(GetTypedArgument<string>(arguments, 0), GetTypedArgument<string>(arguments, 1));
        var grant = await services.GetRequiredService<FederationService>().CreateGrantAsync(request, cancellationToken);
        WriteJson(grant);
    }

    /// <summary>
    /// Gets a federation grant including its API key.
    /// </summary>
    public async Task GetFederationGrantAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var grant = await services.GetRequiredService<FederationService>().GetGrantAsync(GetTypedArgument<string>(arguments, 0), cancellationToken)
            ?? throw new ArgumentException("No federation grant exists with the supplied id.", nameof(arguments));
        WriteJson(grant);
    }

    /// <summary>
    /// Updates a federation grant without rotating its API key.
    /// </summary>
    public async Task UpdateFederationGrantAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var request = new UpdateFederationGrantRequest(GetTypedArgument<string>(arguments, 1), GetTypedArgument<string>(arguments, 2));
        var grant = await services.GetRequiredService<FederationService>().UpdateGrantAsync(GetTypedArgument<string>(arguments, 0), request, cancellationToken)
            ?? throw new ArgumentException("No federation grant exists with the supplied id.", nameof(arguments));
        WriteJson(new FederationGrantSummary(grant.Id, grant.Name, grant.PolicyText, grant.CreatedUtc, grant.LastUpdatedUtc));
    }

    /// <summary>
    /// Deletes a federation grant.
    /// </summary>
    public async Task DeleteFederationGrantAsync(string[] arguments, CancellationToken cancellationToken)
    {
        bool deleted = await services.GetRequiredService<FederationService>().DeleteGrantAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        if (!deleted)
        {
            throw new ArgumentException("No federation grant exists with the supplied id.", nameof(arguments));
        }
    }

    /// <summary>
    /// Lists federation peers without API keys.
    /// </summary>
    public async Task ListFederationPeersAsync(string[] arguments, CancellationToken cancellationToken)
    {
        EnsureNoArguments(arguments);
        var peers = await services.GetRequiredService<FederationService>().ListPeersAsync(cancellationToken);
        WriteJson(peers);
    }

    /// <summary>
    /// Creates a federation peer, validating its policy endpoint unless the optional skip-validation argument is true.
    /// </summary>
    public async Task CreateFederationPeerAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var request = new CreateFederationPeerRequest(
            GetTypedArgument<string>(arguments, 0),
            GetTypedArgument<string>(arguments, 1),
            GetTypedArgument<string>(arguments, 2),
            arguments.Length > 3 && GetTypedArgument<bool>(arguments, 3));
        var peer = await services.GetRequiredService<FederationService>().CreatePeerAsync(request, cancellationToken);
        WriteJson(peer);
    }

    /// <summary>
    /// Updates a federation peer, validating its policy endpoint unless the optional skip-validation argument is true.
    /// </summary>
    public async Task UpdateFederationPeerAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var request = new UpdateFederationPeerRequest(
            GetTypedArgument<string>(arguments, 1),
            GetTypedArgument<string>(arguments, 2),
            GetTypedArgument<string>(arguments, 3),
            arguments.Length > 4 && GetTypedArgument<bool>(arguments, 4));
        var peer = await services.GetRequiredService<FederationService>().UpdatePeerAsync(GetTypedArgument<string>(arguments, 0), request, cancellationToken)
            ?? throw new ArgumentException("No federation peer exists with the supplied id.", nameof(arguments));
        WriteJson(peer);
    }

    /// <summary>
    /// Deletes a federation peer.
    /// </summary>
    public async Task DeleteFederationPeerAsync(string[] arguments, CancellationToken cancellationToken)
    {
        bool deleted = await services.GetRequiredService<FederationService>().DeletePeerAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        if (!deleted)
        {
            throw new ArgumentException("No federation peer exists with the supplied id.", nameof(arguments));
        }
    }

    /// <summary>
    /// Runs conversion from the raw database into the derived database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ConvertAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<ConversionService>().ConvertAsync(cancellationToken);

        WriteKeyValue("contacts_total", result.ContactCount);
        WriteKeyValue("contact_identities_total", result.ContactIdentityCount);
        WriteKeyValue("interactions_total", result.InteractionCount);
        WriteStats(result.Stats);
    }

    /// <summary>
    /// Runs one Microsoft conversion resource.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ConvertMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        switch (GetTypedArgument<MicrosoftImportResource>(arguments, 0))
        {
            case MicrosoftImportResource.Contacts:
                {
                    var result = await services.GetRequiredService<MicrosoftContactConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_contacts_total", result.SourceContactCount);
                    WriteKeyValue("contacts_created", result.CreatedContactCount);
                    WriteKeyValue("contacts_updated", result.UpdatedContactCount);
                    WriteKeyValue("contacts_skipped", result.SkippedContactCount);
                    WriteKeyValue("source_notes_total", result.SourceNoteCount);
                    return;
                }

            case MicrosoftImportResource.Email:
                {
                    var result = await services.GetRequiredService<MicrosoftEmailConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_messages_total", result.SourceMessageCount);
                    WriteKeyValue("conversations_total", result.ConversationCount);
                    WriteKeyValue("interactions_created", result.CreatedInteractionCount);
                    WriteKeyValue("interactions_updated", result.UpdatedInteractionCount);
                    WriteKeyValue("interactions_skipped", result.SkippedInteractionCount);
                    return;
                }

            case MicrosoftImportResource.Calendar:
                {
                    var result = await services.GetRequiredService<MicrosoftEventConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_events_total", result.SourceEventCount);
                    WriteKeyValue("interactions_created", result.CreatedInteractionCount);
                    WriteKeyValue("interactions_updated", result.UpdatedInteractionCount);
                    WriteKeyValue("interactions_skipped", result.SkippedInteractionCount);
                    return;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(arguments), "Unsupported Microsoft conversion resource.");
        }
    }

    /// <summary>
    /// Runs one LinkedIn conversion resource.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ConvertLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        switch (GetTypedArgument<LinkedInImportResource>(arguments, 0))
        {
            case LinkedInImportResource.Connections:
                {
                    var result = await services.GetRequiredService<LinkedInConnectionConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_connections_total", result.SourceConnectionCount);
                    WriteKeyValue("identities_created", result.CreatedIdentityCount);
                    WriteKeyValue("identities_updated", result.UpdatedIdentityCount);
                    WriteKeyValue("identities_skipped", result.SkippedIdentityCount);
                    return;
                }

            case LinkedInImportResource.Inbox:
                {
                    var result = await services.GetRequiredService<LinkedInConversationConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_messages_total", result.SourceMessageCount);
                    WriteKeyValue("conversations_total", result.ConversationCount);
                    WriteKeyValue("interactions_created", result.CreatedInteractionCount);
                    WriteKeyValue("interactions_updated", result.UpdatedInteractionCount);
                    WriteKeyValue("interactions_skipped", result.SkippedInteractionCount);
                    return;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(arguments), "Unsupported LinkedIn conversion resource.");
        }
    }

    /// <summary>
    /// Runs refinement on derived interactions.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichInteractionsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichInteractionsAsync(cancellationToken);

        Console.WriteLine($"processed={result.Processed}");
        Console.WriteLine($"filtered_private={result.FilteredPrivate}");
        Console.WriteLine($"filtered_irrelevant={result.FilteredIrrelevant}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs refinement for one chosen derived interaction identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichInteractionAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichInteractionAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine($"processed={result.Processed}");
        Console.WriteLine($"filtered_private={result.FilteredPrivate}");
        Console.WriteLine($"filtered_irrelevant={result.FilteredIrrelevant}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs refinement on derived contacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichContactsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichContactsAsync(cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs refinement for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichContactAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs contact deduplication on all unresolved identities.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task DeduplicateContactsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().DeduplicateContactsAsync(cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs contact deduplication for one chosen unresolved identity identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task DeduplicateContactAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().DeduplicateContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs contact attribution and contact rollup on all eligible contacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task RollupContactsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().RollupContactsAsync(cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs contact attribution for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task AttributeContactAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().AttributeContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs contact rollup for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task RollupContactAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().RollupContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine($"contacts_processed={result.ContactsProcessed}");
        Console.WriteLine($"contacts_skipped={result.ContactsSkipped}");
        Console.WriteLine($"errors={result.Errors}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Sends a message to the Evelyn assistant agent and prints the response.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task AssistantAsync(string[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string question = GetTypedArgument<string>(arguments, 0);
        string? conversationId = GetOptionalStringArgument(arguments, 1);
        var response = await services.GetRequiredService<AssistantService>().AskAsync(question, conversationId, cancellationToken);
        Console.WriteLine($"answer: \"{response.Answer}\"");
        Console.WriteLine($"conversation_id: {response.ConversationId}");
        Console.WriteLine($"usage: {JsonSerializer.Serialize(response.Usage, CompactJsonOptions)}");
    }

    /// <summary>
    /// Runs a configured agent by key with the supplied prompt and prints the response text.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task RunAgentAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string agentKey = GetTypedArgument<string>(arguments, 0);
        string prompt = arguments.Length > 1 ? string.Join(" ", arguments.Skip(1)) : throw new IndexOutOfRangeException("Missing required prompt argument.");

        var agentFactory = services.GetRequiredService<IAIAgentFactory>();
        var agent = await agentFactory.CreateAsync(agentKey, services, cancellationToken);

        try
        {
            var session = await agent.CreateSessionAsync(cancellationToken);
            var response = await agent.RunAsync(prompt, session, options: null, cancellationToken);
            Console.WriteLine(response.Text ?? string.Empty);
        }
        finally
        {
            (agent as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// Loads one LinkedIn profile through the cache-backed profile client and prints the result as JSON.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task LoadLinkedInProfileAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<ILinkedInProfileClient>().GetProfileAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);

        Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
    }

    /// <summary>
    /// Imports one LinkedIn resource resume into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportLinkedInResumeAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Resume,
            resumeRunId: GetOptionalGuidArgument(arguments, 1), cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Imports one LinkedIn resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Full, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Imports one LinkedIn resource incrementally into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportLinkedInIncrementalAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Incremental,
            fromTimestampUtc: GetOptionalDateTimeArgument(arguments, 1), cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Imports one Microsoft resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Full,
            filter: GetOptionalStringArgument(arguments, 1),
            select: GetOptionalStringArgument(arguments, 2),
            startDateTimeUtc: GetOptionalDateTimeArgument(arguments, 3),
            endDateTimeUtc: GetOptionalDateTimeArgument(arguments, 4),
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Imports one Microsoft resource incrementally into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportMicrosoftIncrementalAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Incremental,
            fromTimestampUtc: GetOptionalDateTimeArgument(arguments, 1), cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Imports one Microsoft resource resume into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportMicrosoftResumeAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Resume,
            resumeRunId: GetOptionalGuidArgument(arguments, 1), cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Reports status information such as database sizes and refinement queue counts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task GetStatusAsync(string[] arguments, CancellationToken cancellationToken)
    {
        try
        {
            int? refreshSeconds = arguments.Length == 0 ? null : int.Parse(arguments[0]);

            if (refreshSeconds is not null && refreshSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(refreshSeconds), "Refresh interval must be greater than zero.");
            }

            var status = await services.GetRequiredService<StatsService>().GetStatusAsync(cancellationToken);
            string[] lines = FormatStatusLines(status, DateTimeOffset.UtcNow, refreshSeconds).ToArray();
            WriteStatusLines(lines);

            if (refreshSeconds is null)
            {
                return;
            }

            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(refreshSeconds.Value), cancellationToken);
                string[] refreshedLines = FormatStatusLines(await services.GetRequiredService<StatsService>().GetStatusAsync(cancellationToken), DateTimeOffset.UtcNow, refreshSeconds).ToArray();
                RedrawStatusLines(lines, refreshedLines);
                lines = refreshedLines;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private static T GetTypedArgument<T>(string[] arguments, int index)
    {
        if (arguments.Length <= index)
        {
            throw new IndexOutOfRangeException($"Missing required argument at index {index}.");
        }

        return ConvertArgument<T>(arguments[index]);
    }

    private static void EnsureNoArguments(string[] arguments)
    {
        if (arguments.Length > 0)
        {
            throw new ArgumentException("This command does not accept arguments.", nameof(arguments));
        }
    }

    private static void WriteJson<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    private static T? GetOptionalTypedArgument<T>(string[] arguments, int index)
    {
        if (arguments.Length <= index)
        {
            return default;
        }

        return ConvertArgument<T>(arguments[index]);
    }

    private static string? GetOptionalStringArgument(string[] arguments, int index)
    {
        if (arguments.Length <= index || arguments[index].Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return arguments[index];
    }

    private static DateTime? GetOptionalDateTimeArgument(string[] arguments, int index)
    {
        if (arguments.Length <= index)
        {
            return null;
        }

        return arguments[index].Equals("null", StringComparison.OrdinalIgnoreCase)
            ? null
            : DateTime.ParseAsUtc(arguments[index]);
    }

    private static Guid? GetOptionalGuidArgument(string[] arguments, int index)
    {
        if (arguments.Length <= index || arguments[index].Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Guid.Parse(arguments[index]);
    }

    private static T ConvertArgument<T>(string value)
    {
        var targetType = typeof(T);

        if (targetType == typeof(string))
        {
            return (T)(object)value;
        }

        if (targetType == typeof(DateTime))
        {
            return (T)(object)DateTime.ParseAsUtc(value);
        }

        if (targetType == typeof(LinkedInImportResource) && value.Equals("messages", StringComparison.OrdinalIgnoreCase))
        {
            return (T)(object)LinkedInImportResource.Inbox;
        }

        if (targetType.IsEnum)
        {
            return (T)Enum.Parse(targetType, value, ignoreCase: true);
        }

        return (T)Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
    }

    private static void EnsureDatabaseDoesNotExist(string path)
    {
        if (File.Exists(path))
        {
            throw new InvalidOperationException($"Database file already exists: {path}");
        }
    }

    private string GetConfiguredDatabasePath(string fileName)
    {
        var options = services.GetRequiredService<IConfiguration>()
            .GetSection("Evelyn")
            .Get<EvelynOptions>() ?? new EvelynOptions();
        return Path.Combine(options.DataDirectory, fileName);
    }
}
