using System.Globalization;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Import;
using Summerdawn.Evelyn.Orchestration;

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
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task CreateRawDbAsync(string[] arguments, CancellationToken cancellationToken)
    {
        string path = GetOptionalTypedArgument<string>(arguments, 0)
            ?? GetConfiguredDatabasePath("raw.db");
        EnsureDatabaseDoesNotExist(path);
        await new SqliteEvelynRawRepository(path).CreateAsync(cancellationToken);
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
        await using var context = CreateDerivedDbContext(path);
        await context.CreateAsync(cancellationToken);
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
        await using var context = CreateSharedDbContext(path);
        await context.CreateAsync(cancellationToken);
        Console.WriteLine($"Shared database created at: {path}");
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
        switch (GetTypedArgument<MicrosoftDownloadResource>(arguments, 0))
        {
            case MicrosoftDownloadResource.Contacts:
                {
                    var result = await services.GetRequiredService<MicrosoftContactConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_contacts_total", result.SourceContactCount);
                    WriteKeyValue("contacts_created", result.CreatedContactCount);
                    WriteKeyValue("contacts_updated", result.UpdatedContactCount);
                    WriteKeyValue("contacts_skipped", result.SkippedContactCount);
                    WriteKeyValue("source_notes_total", result.SourceNoteCount);
                    return;
                }

            case MicrosoftDownloadResource.Email:
                {
                    var result = await services.GetRequiredService<MicrosoftEmailConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_messages_total", result.SourceMessageCount);
                    WriteKeyValue("conversations_total", result.ConversationCount);
                    WriteKeyValue("interactions_created", result.CreatedInteractionCount);
                    WriteKeyValue("interactions_updated", result.UpdatedInteractionCount);
                    WriteKeyValue("interactions_skipped", result.SkippedInteractionCount);
                    return;
                }

            case MicrosoftDownloadResource.Calendar:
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
        switch (GetTypedArgument<LinkedInDownloadResource>(arguments, 0))
        {
            case LinkedInDownloadResource.Connections:
                {
                    var result = await services.GetRequiredService<LinkedInConnectionConversionWorker>().RunAsync(cancellationToken);
                    WriteKeyValue("source_connections_total", result.SourceConnectionCount);
                    WriteKeyValue("identities_created", result.CreatedIdentityCount);
                    WriteKeyValue("identities_updated", result.UpdatedIdentityCount);
                    WriteKeyValue("identities_skipped", result.SkippedIdentityCount);
                    return;
                }

            case LinkedInDownloadResource.Inbox:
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
    /// Sends a query to the Evelyn agent and prints the response.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task QueryAsync(string[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string response = await services.GetRequiredService<QueryService>().AskAsync(arguments[0]);
        Console.WriteLine(response);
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
    /// Downloads LinkedIn export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task DownloadLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DownloadService>();
        return service.DownloadLinkedInAsync(GetTypedArgument<LinkedInDownloadResource>(arguments, 0),
            GetOptionalStringArgument(arguments, 1),
            cancellationToken);
    }

    /// <summary>
    /// Downloads Microsoft Graph export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task DownloadMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DownloadService>();
        var resource = GetTypedArgument<MicrosoftDownloadResource>(arguments, 0);
        string? output = GetOptionalStringArgument(arguments, 1);
        string? filter = GetOptionalStringArgument(arguments, 2);
        string? select = GetOptionalStringArgument(arguments, 3);
        var start = GetOptionalDateTimeArgument(arguments, 4);
        var end = GetOptionalDateTimeArgument(arguments, 5);
        return service.DownloadMicrosoftAsync(resource, output, filter, select, start, end, cancellationToken);
    }

    /// <summary>
    /// Downloads Microsoft Graph export data incrementally from the latest completed run.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task DownloadMicrosoftIncrementalAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DownloadService>();
        var resource = GetTypedArgument<MicrosoftDownloadResource>(arguments, 0);
        string? output = GetOptionalStringArgument(arguments, 1);
        return service.DownloadMicrosoftIncrementalAsync(resource, output, cancellationToken);
    }

    /// <summary>
    /// Resumes LinkedIn export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ResumeLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DownloadService>();
        string? output = GetOptionalStringArgument(arguments, 1);
        string? runName = GetOptionalStringArgument(arguments, 2);
        return service.ResumeLinkedInAsync(GetTypedArgument<LinkedInDownloadResource>(arguments, 0), output, runName, cancellationToken);
    }

    /// <summary>
    /// Resumes Microsoft Graph export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ResumeMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DownloadService>();
        string? output = GetOptionalStringArgument(arguments, 1);
        string? runName = GetOptionalStringArgument(arguments, 2);
        return service.ResumeMicrosoftAsync(GetTypedArgument<MicrosoftDownloadResource>(arguments, 0), output, runName, cancellationToken);
    }

    /// <summary>
    /// Imports one LinkedIn export resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportLinkedInAsync(
            GetTypedArgument<LinkedInDownloadResource>(arguments, 0),
            GetOptionalStringArgument(arguments, 1),
            GetOptionalStringArgument(arguments, 2),
            cancellationToken);
    }

    /// <summary>
    /// Imports one Microsoft export resource into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ImportService>();
        return service.ImportMicrosoftAsync(
            GetTypedArgument<MicrosoftDownloadResource>(arguments, 0),
            GetOptionalStringArgument(arguments, 1),
            GetOptionalStringArgument(arguments, 2),
            cancellationToken);
    }

    /// <summary>
    /// Imports one Microsoft resource directly into raw tables without filesystem artifacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ImportDirectMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DirectImportService>();
        var resource = GetTypedArgument<MicrosoftDownloadResource>(arguments, 0);
        var mode = ParseDirectImportMode(GetOptionalStringArgument(arguments, 1));

        Guid? resumeRunId = null;
        DateTime? fromTimestampUtc = null;
        string? filter = null;
        string? select = null;
        DateTime? startDateTimeUtc = null;
        DateTime? endDateTimeUtc = null;

        switch (mode)
        {
            case DirectImportMode.Resume:
                resumeRunId = GetOptionalGuidArgument(arguments, 2);
                break;
            case DirectImportMode.Incremental:
                fromTimestampUtc = GetOptionalDateTimeArgument(arguments, 2);
                break;
            default:
                filter = GetOptionalStringArgument(arguments, 2);
                select = GetOptionalStringArgument(arguments, 3);
                startDateTimeUtc = GetOptionalDateTimeArgument(arguments, 4);
                endDateTimeUtc = GetOptionalDateTimeArgument(arguments, 5);
                break;
        }

        var runId = await service.ImportMicrosoftAsync(
            resource,
            mode,
            resumeRunId,
            fromTimestampUtc,
            filter,
            select,
            startDateTimeUtc,
            endDateTimeUtc,
            cancellationToken);

        WriteKeyValue("run-id", runId);
    }

    /// <summary>
    /// Imports one LinkedIn resource directly into raw tables without filesystem artifacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ImportDirectLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<DirectImportService>();
        var mode = ParseDirectImportMode(GetOptionalStringArgument(arguments, 1));
        var runId = await service.ImportLinkedInAsync(
            GetTypedArgument<LinkedInDownloadResource>(arguments, 0),
            mode,
            GetOptionalGuidArgument(arguments, 2),
            GetOptionalDateTimeArgument(arguments, 3),
            cancellationToken);

        WriteKeyValue("run-id", runId);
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
        if (arguments.Length <= index)
        {
            return null;
        }

        return arguments[index].Equals("null", StringComparison.OrdinalIgnoreCase)
            ? null
            : arguments[index];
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

    private static DirectImportMode ParseDirectImportMode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DirectImportMode.Full;
        }

        return Enum.Parse<DirectImportMode>(value, ignoreCase: true);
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

        if (targetType == typeof(LinkedInDownloadResource) && value.Equals("messages", StringComparison.OrdinalIgnoreCase))
        {
            return (T)(object)LinkedInDownloadResource.Inbox;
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

    private static void WriteStats(IReadOnlyDictionary<string, int> stats)
    {
        foreach (var (key, value) in stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            WriteKeyValue(key, value);
        }
    }

    private static void WriteKeyValue(string key, object? value) => Console.WriteLine($"{key}={value}");

    private static EvelynDerivedDbContext CreateDerivedDbContext(string path)
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
        optionsBuilder.UseSqlite(BuildSqliteConnectionString(path));
        return new EvelynDerivedDbContext(optionsBuilder.Options);
    }

    private static EvelynSharedDbContext CreateSharedDbContext(string path)
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynSharedDbContext>();
        optionsBuilder.UseSqlite(BuildSqliteConnectionString(path));
        return new EvelynSharedDbContext(optionsBuilder.Options);
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    private string GetConfiguredDatabasePath(string fileName)
    {
        var options = services.GetRequiredService<IConfiguration>()
            .GetSection("Evelyn")
            .Get<EvelynOptions>() ?? new EvelynOptions();
        return Path.Combine(options.DataDirectory, fileName);
    }
}
