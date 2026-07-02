using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Imports Microsoft connector pages directly into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class MicrosoftDirectImportWorker(IRawRepositoryForImport rawRepository, MicrosoftGraphPageClient pageClient,
     IOptions<MicrosoftConnectorOptions> options, ILogger<MicrosoftDirectImportWorker> logger)
{
    private const int DefaultPageSize = 200;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Runs one direct Microsoft import worker.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="mode">The worker initialization mode.</param>
    /// <param name="resumeRunId">The optional run identifier to resume.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="filter">The optional OData filter for full imports.</param>
    /// <param name="select">The optional select clause for full imports.</param>
    /// <param name="startDateTimeUtc">The optional calendar range start for full imports.</param>
    /// <param name="endDateTimeUtc">The optional calendar range end for full imports.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunAsync(MicrosoftDownloadResource resource, DirectImportMode mode, Guid? resumeRunId = null,
        DateTime? fromTimestampUtc = null, string? filter = null, string? select = null, DateTime? startDateTimeUtc = null, DateTime? endDateTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting direct Microsoft import worker for {Resource} in {Mode} mode.", resource, mode);

        // Keep full-mode overrides constrained to fresh runs so resumed and incremental runs cannot silently change their scope.
        if (mode != DirectImportMode.Full && (!string.IsNullOrWhiteSpace(filter) || !string.IsNullOrWhiteSpace(select) || startDateTimeUtc.HasValue || endDateTimeUtc.HasValue))
        {
            throw new InvalidOperationException("Filter, select, and calendar range overrides are only supported for full Microsoft imports.");
        }

        // Keep the raw write boundary inside this worker so each run owns its connection and run checkpointing.
        await using var connection = rawRepository.OpenConnection();

        string runType = BuildRunType(resource);
        string resourceName = GetResourceDefinition(resource).ManifestName;
        var (runId, details) = await InitializeRunAsync(connection, resource, runType, mode, resumeRunId, fromTimestampUtc, filter, select, startDateTimeUtc,
            endDateTimeUtc, cancellationToken);

        // Microsoft downloads advance through page cursors first and only then move to the next calendar slice.
        try
        {
            var pages = CreatePageStream(resource, mode, details, cancellationToken);

            await foreach (var page in pages)
            {
                int pageNumber = details.LastCompletedPageNumber + 1;
                logger.LogDebug("Downloading Microsoft {Resource} page {PageNumber}.", resource, pageNumber);

                if (page.ItemCount > 0)
                {
                    // Parse the provider details once so the same JSON document is used for import and not reparsed inside the repository.
                    using var document = JsonDocument.Parse(page.Json);
                    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                    var checkpointDetails = details with
                    {
                        LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                        ContinuationToken = page.ContinuationToken,
                    };

                    try
                    {
                        // Persist the page import and the checkpoint together so resume never advances past data that did not reach raw.db.
                        await rawRepository.ImportMicrosoftPageAsync(connection, CreateSourceRunReference(runId), resourceName, document.RootElement, cancellationToken);
                        await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Running.ToString(),
                            Serialize(checkpointDetails), null, cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                        details = checkpointDetails;
                    }
                    catch (Exception ex)
                    {
                        // Roll back the raw write first, then persist the last known-good checkpoint plus the provider error details.
                        await transaction.RollbackAsync(cancellationToken);
                        logger.LogError(ex, "Failed to import Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
                        await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Faulted.ToString(), Serialize(details),
                            SerializeRunError(ex), cancellationToken);
                        logger.LogWarning("Microsoft import run {RunId} ended in {State}: pages={PageCount}.",
                            runId, DirectImportRunState.Faulted, details.LastCompletedPageNumber);
                        return runId;
                    }
                }
                else
                {
                    // Even empty pages can advance the provider cursor, so checkpoint them too.
                    var checkpointDetails = details with
                    {
                        LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                        ContinuationToken = page.ContinuationToken,
                    };

                    await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Running.ToString(),
                        Serialize(checkpointDetails), null, cancellationToken);
                    details = checkpointDetails;
                }

                logger.LogInformation("Imported Microsoft page {PageNumber} with {ItemCount} item(s); next page {NextPage}.",
                    pageNumber, page.ItemCount, page.ContinuationToken is null ? "complete" : "pending");
            }
        }
        catch (Exception ex)
        {
            // Persist the pre-page checkpoint on download failure because no new data reached the raw tables.
            int pageNumber = details.LastCompletedPageNumber + 1;
            logger.LogError(ex, "Failed to download Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
            await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Faulted.ToString(), Serialize(details),
                SerializeRunError(ex), cancellationToken);
            logger.LogWarning("Microsoft import run {RunId} ended in {State}: pages={PageCount}.",
                runId, DirectImportRunState.Faulted, details.LastCompletedPageNumber);
            return runId;
        }

        // Clear the cursor on completion so resume cannot restart a run that has already fully finished.
        details.ContinuationToken = null;
        await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Completed.ToString(), Serialize(details), null, cancellationToken);
        logger.LogInformation("Completed Microsoft import run {RunId}: state={State}, pages={PageCount}.",
            runId, DirectImportRunState.Completed, details.LastCompletedPageNumber);
        return runId;
    }

    /// <summary>
    /// Restores or creates the provider-specific details record that backs one direct Microsoft run.
    /// </summary>
    private async Task<(Guid RunId, MicrosoftDirectImportDetails Details)> InitializeRunAsync(SqliteConnection connection, MicrosoftDownloadResource resource, string runType,
        DirectImportMode mode, Guid? resumeRunId, DateTime? fromTimestampUtc, string? filter, string? select, DateTime? startDateTimeUtc, DateTime? endDateTimeUtc,
        CancellationToken cancellationToken)
    {
        if (mode == DirectImportMode.Resume)
        {
            // Resume mode restores the stored details first so the worker continues from the last persisted checkpoint.
            var existingRun = resumeRunId.HasValue
                ? await rawRepository.LoadRunAsync(connection, resumeRunId.Value, cancellationToken)
                : await rawRepository.LoadLatestRunAsync(connection, runType,
                    [DirectImportRunState.Running.ToString(), DirectImportRunState.Faulted.ToString()], cancellationToken);

            if (existingRun is null)
            {
                throw new InvalidOperationException($"No resumable run was found for type '{runType}'.");
            }

            var details = Deserialize(existingRun.DetailsJson);
            await rawRepository.UpdateRunAsync(connection, existingRun.Id, DirectImportRunState.Running.ToString(), Serialize(details), null, cancellationToken);
            return (existingRun.Id, details);
        }

        // Fresh runs either derive a baseline from the last completed run or start from the full request shape.
        var newDetails = mode == DirectImportMode.Incremental
            ? await CreateIncrementalDetailsAsync(connection, resource, runType, fromTimestampUtc, cancellationToken)
            : CreateFullDetails(resource, filter, select, startDateTimeUtc, endDateTimeUtc);

        var createdRun = await rawRepository.CreateRunAsync(connection, runType, Serialize(newDetails), cancellationToken);
        return (createdRun.Id, newDetails);
    }

    /// <summary>
    /// Builds the details record for an incremental Microsoft run.
    /// </summary>
    private async Task<MicrosoftDirectImportDetails> CreateIncrementalDetailsAsync(SqliteConnection connection, MicrosoftDownloadResource resource, string runType,
        DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        DateTime baselineUtc;
        if (fromTimestampUtc.HasValue)
        {
            baselineUtc = DateTime.NormalizeToUtc(fromTimestampUtc.Value);
        }
        else
        {
            var completedRun = await rawRepository.LoadLatestRunAsync(connection, runType, [DirectImportRunState.Completed.ToString()], cancellationToken);
            if (completedRun is null)
            {
                return CreateFullDetails(resource, filter: null, select: null, start: null, end: null);
            }

            baselineUtc = completedRun.CreatedAtUtc;
        }

        if (resource == MicrosoftDownloadResource.Calendar)
        {
            // Calendar incremental imports use a safety overlap because calendarView does not support last-modified filtering.
            var nowUtc = DateTime.UtcNow;
            var end = GetEndOfDayUtc(nowUtc);
            var start = baselineUtc.ToUniversalTime().AddDays(-30);
            return CreateFullDetails(resource, filter: null, select: null, start, end);
        }

        // Contacts and mail can filter directly on the Graph lastModifiedDateTime field.
        string filter = $"lastModifiedDateTime ge {baselineUtc.ToUniversalTime():O}";
        return CreateFullDetails(resource, filter, select: null, start: null, end: null);
    }

    /// <summary>
    /// Builds the details record for a full Microsoft run.
    /// </summary>
    private MicrosoftDirectImportDetails CreateFullDetails(MicrosoftDownloadResource resource, string? filter, string? select, DateTime? start, DateTime? end)
    {
        _ = options.Value.TenantId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:TenantId' configuration.");
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);
        string? normalizedFilter = string.IsNullOrWhiteSpace(filter) ? null : filter;

        if (resourceDefinition.ManifestName == "calendar" && !string.IsNullOrWhiteSpace(normalizedFilter))
        {
            throw new InvalidOperationException("Filtering is not supported for the calendar view.");
        }

        if (resourceDefinition.ManifestName == "calendar" && start is null && end is null)
        {
            // Calendar windows need a bounded default span because the Graph API requires explicit start and end values.
            end = GetEndOfDayUtc(DateTime.UtcNow);
            start = end.Value.AddDays(-7300);
        }

        if (resourceDefinition.ManifestName == "calendar" && (start is null || end is null))
        {
            throw new InvalidOperationException("Calendar imports require both start and end timestamps, or neither to use the default 20-year window.");
        }

        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");
        string effectiveSelect = string.IsNullOrWhiteSpace(select) ? resourceDefinition.DefaultSelect : select;

        return new MicrosoftDirectImportDetails
        {
            UserId = userId,
            Filter = normalizedFilter,
            StartDateTime = startIso,
            EndDateTime = endIso,
            Select = effectiveSelect,
            ContinuationToken = null,
            LastCompletedPageNumber = 0,
            PageSize = DefaultPageSize,
        };
    }

    /// <summary>
    /// Recreates the page stream for a fresh or resumed Microsoft direct import.
    /// </summary>
    private IAsyncEnumerable<MicrosoftPageResult> CreatePageStream(MicrosoftDownloadResource resource, DirectImportMode mode, MicrosoftDirectImportDetails details,
        CancellationToken cancellationToken)
    {
        // Resumed runs prefer the stored cursor, but the very first page can still be retried from the original request shape.
        if (mode == DirectImportMode.Resume)
        {
            if (!string.IsNullOrWhiteSpace(details.ContinuationToken))
            {
                return pageClient.GetPagesAsync(details.ContinuationToken, cancellationToken);
            }

            if (details.LastCompletedPageNumber > 0)
            {
                throw new InvalidOperationException("Microsoft resume runs require a continuation token after at least one persisted page.");
            }
        }

        return pageClient.GetPagesAsync(resource, details.UserId, details.Filter, details.Select, details.StartDateTime, details.EndDateTime, details.PageSize,
            cancellationToken);
    }

    /// <summary>
    /// Deserializes one persisted Microsoft direct-import details record.
    /// </summary>
    private static MicrosoftDirectImportDetails Deserialize(string detailsJson) =>
        JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(detailsJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize Microsoft direct import details.");

    /// <summary>
    /// Serializes one Microsoft direct-import details record for persistence.
    /// </summary>
    private static string Serialize(MicrosoftDirectImportDetails details) => JsonSerializer.Serialize(details, JsonOptions);

    /// <summary>
    /// Serializes one provider exception into the compact error details stored on the run row.
    /// </summary>
    private static string SerializeRunError(Exception exception)
    {
        var details = new
        {
            type = exception.GetType().FullName,
            message = exception.Message,
        };

        return JsonSerializer.Serialize(details);
    }

    /// <summary>
    /// Builds the stable provider/resource discriminator stored on the raw run row.
    /// </summary>
    private static string BuildRunType(MicrosoftDownloadResource resource) => $"Microsoft/{resource.ToString().ToLowerInvariant()}";

    /// <summary>
    /// Builds the synthetic direct-import source reference stored on imported raw rows.
    /// </summary>
    private static string CreateSourceRunReference(Guid runId) => $"run://{runId:D}";

    /// <summary>
    /// Computes the final UTC instant of the calendar day containing the supplied time.
    /// </summary>
    private static DateTime GetEndOfDayUtc(DateTime value) =>
        DateTime.SpecifyKind(value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

    /// <summary>
    /// Maps one Microsoft resource enum to its manifest name, endpoint, and default select clause.
    /// </summary>
    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftDownloadResource resource)
    {
        const string defaultEmailSelect =
            "id,changeKey,conversationId,conversationIndex,internetMessageId,subject,from,sender," +
            "toRecipients,ccRecipients,bccRecipients,bodyPreview,sentDateTime," +
            "receivedDateTime,createdDateTime,lastModifiedDateTime";

        const string defaultContactsSelect =
            "id,changeKey,displayName,givenName,surname,companyName,jobTitle,emailAddresses," +
            "businessPhones,homePhones,mobilePhone,categories,personalNotes," +
            "createdDateTime,lastModifiedDateTime";

        const string defaultCalendarSelect =
            "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance," +
            "sensitivity,organizer,attendees,start,end,location,locations,isAllDay," +
            "isCancelled,isOrganizer,showAs,createdDateTime,lastModifiedDateTime,categories,iCalUId";

        return resource switch
        {
            MicrosoftDownloadResource.Email => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            MicrosoftDownloadResource.Calendar => new MicrosoftResourceDefinition("calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);
}
