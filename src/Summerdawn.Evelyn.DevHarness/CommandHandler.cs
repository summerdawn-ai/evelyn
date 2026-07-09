using System.Globalization;
using System.Text.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;
using Summerdawn.Evelyn.Orchestration;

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

    /// <summary>
    /// Creates the raw Evelyn database.
    /// </summary>
    /// <param name="arguments">Optional positional arguments for the command.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> CreateRawDbAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("raw.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, typeof(SqliteEvelynRawRepository).Namespace!, cancellationToken);
        return new TextCommandResult($"Raw database created at: {path}", new Dictionary<string, object?> { ["path"] = path });
    }

    /// <summary>
    /// Creates the derived Evelyn database.
    /// </summary>
    /// <param name="arguments">Optional positional arguments for the command.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> CreateDerivedDbAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("derived.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.Derived", cancellationToken);
        return new TextCommandResult($"Derived database created at: {path}", new Dictionary<string, object?> { ["path"] = path });
    }

    /// <summary>
    /// Creates the shared Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> CreateSharedDbAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("shared.db");
        EnsureDatabaseDoesNotExist(path);
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.Shared", cancellationToken);
        return new TextCommandResult($"Shared database created at: {path}", new Dictionary<string, object?> { ["path"] = path });
    }

    /// <summary>
    /// Runs conversion from the raw database into the derived database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ConvertAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<ConversionService>().ConvertAsync(cancellationToken);

        var dict = new Dictionary<string, object?>
        {
            ["contacts_total"] = result.ContactCount,
            ["contact_identities_total"] = result.ContactIdentityCount,
            ["interactions_total"] = result.InteractionCount,
        };
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            dict[key] = value;
        }

        return new KeyValueCommandResult(dict);
    }

    /// <summary>
    /// Runs one Microsoft conversion resource.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ConvertMicrosoftAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        switch (GetTypedArgument<MicrosoftImportResource>(arguments, 0))
        {
            case MicrosoftImportResource.Contacts:
                {
                    var result = await services.GetRequiredService<MicrosoftContactConversionWorker>().RunAsync(cancellationToken);
                    return new KeyValueCommandResult(new Dictionary<string, object?>
                    {
                        ["source_contacts_total"] = result.SourceContactCount,
                        ["contacts_created"] = result.CreatedContactCount,
                        ["contacts_updated"] = result.UpdatedContactCount,
                        ["contacts_skipped"] = result.SkippedContactCount,
                        ["source_notes_total"] = result.SourceNoteCount,
                    });
                }

            case MicrosoftImportResource.Email:
                {
                    var result = await services.GetRequiredService<MicrosoftEmailConversionWorker>().RunAsync(cancellationToken);
                    return new KeyValueCommandResult(new Dictionary<string, object?>
                    {
                        ["source_messages_total"] = result.SourceMessageCount,
                        ["conversations_total"] = result.ConversationCount,
                        ["interactions_created"] = result.CreatedInteractionCount,
                        ["interactions_updated"] = result.UpdatedInteractionCount,
                        ["interactions_skipped"] = result.SkippedInteractionCount,
                    });
                }

            case MicrosoftImportResource.Calendar:
                {
                    var result = await services.GetRequiredService<MicrosoftEventConversionWorker>().RunAsync(cancellationToken);
                    return new KeyValueCommandResult(new Dictionary<string, object?>
                    {
                        ["source_events_total"] = result.SourceEventCount,
                        ["interactions_created"] = result.CreatedInteractionCount,
                        ["interactions_updated"] = result.UpdatedInteractionCount,
                        ["interactions_skipped"] = result.SkippedInteractionCount,
                    });
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(arguments), "Unsupported Microsoft conversion resource.");
        }
    }

    /// <summary>
    /// Runs one LinkedIn conversion resource.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ConvertLinkedInAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        switch (GetTypedArgument<LinkedInImportResource>(arguments, 0))
        {
            case LinkedInImportResource.Connections:
                {
                    var result = await services.GetRequiredService<LinkedInConnectionConversionWorker>().RunAsync(cancellationToken);
                    return new KeyValueCommandResult(new Dictionary<string, object?>
                    {
                        ["source_connections_total"] = result.SourceConnectionCount,
                        ["identities_created"] = result.CreatedIdentityCount,
                        ["identities_updated"] = result.UpdatedIdentityCount,
                        ["identities_skipped"] = result.SkippedIdentityCount,
                    });
                }

            case LinkedInImportResource.Inbox:
                {
                    var result = await services.GetRequiredService<LinkedInConversationConversionWorker>().RunAsync(cancellationToken);
                    return new KeyValueCommandResult(new Dictionary<string, object?>
                    {
                        ["source_messages_total"] = result.SourceMessageCount,
                        ["conversations_total"] = result.ConversationCount,
                        ["interactions_created"] = result.CreatedInteractionCount,
                        ["interactions_updated"] = result.UpdatedInteractionCount,
                        ["interactions_skipped"] = result.SkippedInteractionCount,
                    });
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(arguments), "Unsupported LinkedIn conversion resource.");
        }
    }

    /// <summary>
    /// Runs refinement on derived interactions.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> EnrichInteractionsAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichInteractionsAsync(cancellationToken);
        return BuildRefinementResult(result.Processed, result.FilteredPrivate, result.FilteredIrrelevant, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs refinement for one chosen derived interaction identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> EnrichInteractionAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichInteractionAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return BuildRefinementResult(result.Processed, result.FilteredPrivate, result.FilteredIrrelevant, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs refinement on derived contacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> EnrichContactsAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichContactsAsync(cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs refinement for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> EnrichContactAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().EnrichContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs contact deduplication on all unresolved identities.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> DeduplicateContactsAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().DeduplicateContactsAsync(cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs contact deduplication for one chosen unresolved identity identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> DeduplicateContactAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().DeduplicateContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs contact attribution and contact rollup on all eligible contacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> RollupContactsAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().RollupContactsAsync(cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs contact attribution for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> AttributeContactAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().AttributeContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Runs contact rollup for one chosen derived contact identifier.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> RollupContactAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<RefinementService>().RollupContactAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return BuildContactRefinementResult(result.ContactsProcessed, result.ContactsSkipped, result.Errors, result.Stats);
    }

    /// <summary>
    /// Sends a query to the Evelyn agent and prints the response.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> QueryAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string question = GetTypedArgument<string>(arguments, 0);
        string? conversationId = GetOptionalStringArgument(arguments, 1);
        var response = await services.GetRequiredService<QueryService>().AskAsync(question, conversationId, cancellationToken);
        return new QueryCommandResult(response.Answer, response.ConversationId);
    }

    /// <summary>
    /// Runs a configured agent by key with the supplied prompt and prints the response text.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> RunAgentAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        string agentKey = GetTypedArgument<string>(arguments, 0);
        string prompt = arguments.Length > 1 ? string.Join(" ", arguments.Skip(1)) : throw new IndexOutOfRangeException("Missing required prompt argument.");

        var agentFactory = services.GetRequiredService<IAIAgentFactory>();
        var agent = await agentFactory.CreateAsync(agentKey, services, cancellationToken);

        try
        {
            var session = await agent.CreateSessionAsync(cancellationToken);
            var response = await agent.RunAsync(prompt, session, options: null, cancellationToken);
            string text = response.Text ?? string.Empty;
            return new TextCommandResult(text, new Dictionary<string, object?> { ["text"] = text });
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
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> LoadLinkedInProfileAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<ILinkedInProfileClient>().GetProfileAsync(GetTypedArgument<string>(arguments, 0), cancellationToken);
        return new JsonPassthroughCommandResult(JsonSerializer.Serialize(result, JsonOptions));
    }

    /// <summary>
    /// Imports one LinkedIn resource resume into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportLinkedInResumeAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Resume,
            resumeRunId: GetOptionalGuidArgument(arguments, 1), cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Imports one LinkedIn resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportLinkedInAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Full, cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Imports one LinkedIn resource incrementally into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportLinkedInIncrementalAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportLinkedInAsync(GetTypedArgument<LinkedInImportResource>(arguments, 0), ImportMode.Incremental,
            fromTimestampUtc: GetOptionalDateTimeArgument(arguments, 1), cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Imports one Microsoft resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportMicrosoftAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Full,
            filter: GetOptionalStringArgument(arguments, 1),
            select: GetOptionalStringArgument(arguments, 2),
            startDateTimeUtc: GetOptionalDateTimeArgument(arguments, 3),
            endDateTimeUtc: GetOptionalDateTimeArgument(arguments, 4),
            cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Imports one Microsoft resource incrementally into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportMicrosoftIncrementalAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Incremental,
            fromTimestampUtc: GetOptionalDateTimeArgument(arguments, 1), cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Imports one Microsoft resource resume into raw tables.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, the caller will emit the result as JSON.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> ImportMicrosoftResumeAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        await service.ImportMicrosoftAsync(GetTypedArgument<MicrosoftImportResource>(arguments, 0), ImportMode.Resume,
            resumeRunId: GetOptionalGuidArgument(arguments, 1), cancellationToken: cancellationToken);
        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    /// <summary>
    /// Reports status information such as database sizes and refinement queue counts.
    /// In JSON mode or single-shot text mode, returns a <see cref="StatusCommandResult"/>.
    /// In refresh text mode, writes directly to the console and handles the loop internally.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="useJson">When <see langword="true"/>, returns a single JSON snapshot and skips the refresh loop.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task<CommandResultBase> GetStatusAsync(string[] arguments, bool useJson, CancellationToken cancellationToken)
    {
        try
        {
            int? refreshSeconds = arguments.Length == 0 ? null : int.Parse(arguments[0]);

            if (refreshSeconds is not null && refreshSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(refreshSeconds), "Refresh interval must be greater than zero.");
            }

            var status = await services.GetRequiredService<AdminService>().GetStatusAsync(cancellationToken);

            // JSON mode and single-shot text mode both return a result for central output handling.
            if (useJson || refreshSeconds is null)
            {
                return new StatusCommandResult(status, DateTimeOffset.UtcNow);
            }

            // Refresh text mode: write directly and loop until cancelled.
            string[] lines = FormatStatusLines(status, DateTimeOffset.UtcNow, refreshSeconds).ToArray();
            WriteStatusLines(lines);

            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(refreshSeconds.Value), cancellationToken);
                status = await services.GetRequiredService<AdminService>().GetStatusAsync(cancellationToken);
                string[] refreshedLines = FormatStatusLines(status, DateTimeOffset.UtcNow, refreshSeconds).ToArray();
                RedrawStatusLines(lines, refreshedLines);
                lines = refreshedLines;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        return new KeyValueCommandResult(new Dictionary<string, object?>());
    }

    private static T GetTypedArgument<T>(string[] arguments, int index)
    {
        if (arguments.Length <= index)
        {
            throw new IndexOutOfRangeException($"Missing required argument at index {index}.");
        }

        return ConvertArgument<T>(arguments[index]);
    }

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

        return (T)System.Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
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

    /// <summary>Builds a refinement result with interaction-level counters plus ordered stats.</summary>
    private static KeyValueCommandResult BuildRefinementResult(int processed, int filteredPrivate, int filteredIrrelevant, int errors,
        IReadOnlyDictionary<string, int> stats)
    {
        var dict = new Dictionary<string, object?>
        {
            ["processed"] = processed,
            ["filtered_private"] = filteredPrivate,
            ["filtered_irrelevant"] = filteredIrrelevant,
            ["errors"] = errors,
        };
        foreach (var (key, value) in stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            dict[key] = value;
        }

        return new KeyValueCommandResult(dict);
    }

    /// <summary>Builds a refinement result with contact-level counters plus ordered stats.</summary>
    private static KeyValueCommandResult BuildContactRefinementResult(int contactsProcessed, int contactsSkipped, int errors,
        IReadOnlyDictionary<string, int> stats)
    {
        var dict = new Dictionary<string, object?>
        {
            ["contacts_processed"] = contactsProcessed,
            ["contacts_skipped"] = contactsSkipped,
            ["errors"] = errors,
        };
        foreach (var (key, value) in stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            dict[key] = value;
        }

        return new KeyValueCommandResult(dict);
    }
}
