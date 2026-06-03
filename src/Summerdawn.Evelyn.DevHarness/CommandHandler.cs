using System.Globalization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Enrich;
using Summerdawn.Evelyn.Query;
using Summerdawn.Evelyn.Ingest;
using Summerdawn.Evelyn.Services;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Executes Evelyn dev harness commands.
/// </summary>
internal sealed class CommandHandler(IServiceProvider services)
{
    /// <summary>
    /// Creates and migrates the clean Evelyn database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task InitDbAsync(CancellationToken cancellationToken)
    {
        var repo = services.GetRequiredService<IEvelynCleanRepository>();
        await repo.CreateAsync(cancellationToken);
        await repo.MigrateAsync(cancellationToken);

        string path = services.GetRequiredService<IOptions<EvelynOptions>>().Value.DatabasePath;
        Console.WriteLine($"Database initialised at: {path}");
    }

    /// <summary>
    /// Creates and migrates the derived Evelyn database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task InitDerivedDbAsync(CancellationToken cancellationToken)
    {
        var repo = services.GetRequiredService<IEvelynDerivedRepository>();
        await repo.CreateAsync(cancellationToken);
        await repo.MigrateAsync(cancellationToken);

        string path = services.GetRequiredService<IOptions<EvelynOptions>>().Value.DerivedDatabasePath;
        Console.WriteLine($"Derived database initialised at: {path}");
    }

    /// <summary>
    /// Creates and migrates the shared Evelyn database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task InitSharedDbAsync(CancellationToken cancellationToken)
    {
        var repo = services.GetRequiredService<IEvelynSharedRepository>();
        await repo.CreateAsync(cancellationToken);
        await repo.MigrateAsync(cancellationToken);

        string path = services.GetRequiredService<IOptions<EvelynOptions>>().Value.SharedDatabasePath;
        Console.WriteLine($"Shared database initialised at: {path}");
    }

    /// <summary>
    /// Runs the stage-two conversion from the raw database into the derived database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task ConvertDerivedAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<ConvertService>().RunAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            cancellationToken);

        Console.WriteLine($"contacts_total={result.ContactCount}");
        Console.WriteLine($"contact_identities_total={result.ContactIdentityCount}");
        Console.WriteLine($"interactions_total={result.InteractionCount}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs stage-three enrichment on derived interactions and contacts.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichDerivedAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<EnrichService>().RunAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            cancellationToken);

        Console.WriteLine($"processed={result.Processed}");
        Console.WriteLine($"filtered_private={result.FilteredPrivate}");
        Console.WriteLine($"filtered_irrelevant={result.FilteredIrrelevant}");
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
    /// Downloads LinkedIn export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task DownloadLinkedInAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<LinkedInDownloadService>();
        string? continueFrom = GetOptionalTypedArgument<string>(arguments, 2);

        return continueFrom is not null
            ? service.ContinueAsync(continueFrom, cancellationToken)
            : service.DownloadAsync(
                GetTypedArgument<LinkedInDownloadResource>(arguments, 0),
                GetOptionalTypedArgument<string>(arguments, 1),
                cancellationToken);
    }

    /// <summary>
    /// Downloads Microsoft Graph export data.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task DownloadMicrosoftAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<MicrosoftDownloadService>();
        string? continueFrom = GetOptionalTypedArgument<string>(arguments, 6);

        return continueFrom is not null
            ? service.ContinueAsync(continueFrom, cancellationToken)
            : service.DownloadAsync(
                GetTypedArgument<MicrosoftDownloadResource>(arguments, 0),
                GetOptionalTypedArgument<string>(arguments, 1),
                GetOptionalTypedArgument<string>(arguments, 2),
                GetOptionalTypedArgument<string>(arguments, 3),
                GetOptionalTypedArgument<DateTimeOffset>(arguments, 4),
                GetOptionalTypedArgument<DateTimeOffset>(arguments, 5),
                cancellationToken);
    }

    /// <summary>
    /// Imports LinkedIn export data into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportLinkedInAsync(string[] arguments, CancellationToken cancellationToken) =>
        services.GetRequiredService<IngestImportService>().ImportLinkedInAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            GetOptionalTypedArgument<string>(arguments, 1),
            cancellationToken);

    /// <summary>
    /// Imports Microsoft export data into the Evelyn database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public Task ImportMicrosoftAsync(string[] arguments, CancellationToken cancellationToken) =>
        services.GetRequiredService<IngestImportService>().ImportMicrosoftAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            GetOptionalTypedArgument<string>(arguments, 1),
            cancellationToken);

    /// <summary>
    /// Rebuilds deterministic clean enrichment data from the raw database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task BuildEnrichmentAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<EnrichmentBuildService>().RebuildAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            cancellationToken);

        Console.WriteLine($"contacts_total={result.ContactCount}");
        Console.WriteLine($"interactions_total={result.InteractionCount}");
        Console.WriteLine($"source_processing_total={result.SourceProcessingCount}");
        foreach (var (key, value) in result.Stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"{key}={value}");
        }
    }

    /// <summary>
    /// Runs LLM interaction enrichment.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichInteractionsAsync(string[] arguments, CancellationToken cancellationToken)
    {
        bool dryRun = arguments.Length > 3 && GetTypedArgument<bool>(arguments, 3);
        var result = await services.GetRequiredService<InteractionEnrichmentService>().EnrichAsync(
            GetOptionalTypedArgument<string>(arguments, 0),
            ParseOptionalCsvArgument(arguments, 1),
            GetOptionalTypedArgument<int>(arguments, 2),
            dryRun,
            cancellationToken);

        Console.WriteLine($"processed={result.Processed}");
        Console.WriteLine($"skipped={result.Skipped}");
        Console.WriteLine($"errors={result.Errors}");
        if (dryRun)
        {
            foreach (var prompt in result.PreparedPrompts)
            {
                Console.WriteLine($"--- {prompt.InteractionId} ---");
                Console.WriteLine(prompt.Prompt);
            }
        }
    }

    /// <summary>
    /// Fetches public LinkedIn profiles and stores the results in the clean database.
    /// </summary>
    /// <param name="arguments">Raw command arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the command.</param>
    public async Task EnrichLinkedInProfilesAsync(string[] arguments, CancellationToken cancellationToken)
    {
        bool force = arguments.Length > 1 && GetTypedArgument<bool>(arguments, 1);
        var result = await services.GetRequiredService<LinkedInProfileEnrichmentService>().EnrichAsync(
            force,
            GetOptionalTypedArgument<int>(arguments, 0),
            cancellationToken);

        Console.WriteLine($"fetched_ok={result.FetchedOk}");
        Console.WriteLine($"fetched_err={result.FetchedErrors}");
        Console.WriteLine($"skipped_no_username={result.SkippedNoUsername}");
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

    private static string[]? ParseOptionalCsvArgument(string[] arguments, int index)
    {
        string? value = GetOptionalTypedArgument<string>(arguments, index);
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static T ConvertArgument<T>(string value)
    {
        var targetType = typeof(T);

        if (targetType == typeof(string))
        {
            return (T)(object)value;
        }

        if (targetType == typeof(DateTimeOffset))
        {
            return (T)(object)DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
        }

        if (targetType == typeof(LinkedInDownloadResource)
            && value.Equals("messages", StringComparison.OrdinalIgnoreCase))
        {
            return (T)(object)LinkedInDownloadResource.Inbox;
        }

        if (targetType.IsEnum)
        {
            return (T)Enum.Parse(targetType, value, ignoreCase: true);
        }

        return (T)System.Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
    }
}
