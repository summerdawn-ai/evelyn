using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Imports Microsoft connector pages directly into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class MicrosoftDirectImportWorker(IEvelynRawRepository rawRepository, MicrosoftDownloader downloader,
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
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunAsync(MicrosoftDownloadResource resource, DirectImportMode mode, Guid? resumeRunId = null,
        DateTime? fromTimestampUtc = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting direct Microsoft import worker for {Resource} in {Mode} mode.", resource, mode);

        // Keep the raw write boundary inside this worker so each run owns its connection and run checkpointing.
        await using var connection = rawRepository.OpenConnection();
        await EnsureForeignKeysAsync(connection, cancellationToken);

        string runType = BuildRunType(resource);
        var (runId, payload) = await InitializeRunAsync(connection, resource, runType, mode, resumeRunId, fromTimestampUtc, cancellationToken);

        // Microsoft downloads advance through page cursors first and only then move to the next calendar slice.
        while (true)
        {
            string? requestUrl = payload.NextLink;
            while (!string.IsNullOrWhiteSpace(requestUrl))
            {
                int pageNumber = payload.LastCompletedPageNumber + 1;
                logger.LogDebug("Downloading Microsoft {Resource} page {PageNumber}.", resource, pageNumber);

                string responseJson;
                try
                {
                    responseJson = await downloader.DownloadPageAsync(requestUrl, cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to download Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
                    await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Faulted, Serialize(payload),
                        DirectImportRunStore.SerializeError(ex), cancellationToken);
                    logger.LogWarning("Microsoft import run {RunId} ended in {State}: pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.",
                        runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                    return runId;
                }

                int itemCount = MicrosoftDownloader.CountItems(responseJson);
                string? nextLink = MicrosoftDownloader.ReadNextLink(responseJson);

                if (itemCount > 0)
                {
                    // Non-empty pages must commit their raw rows and run checkpoint together so retries cannot double-apply a partial page.
                    using var document = JsonDocument.Parse(responseJson);
                    await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                    var checkpointPayload = payload with
                    {
                        LastCompletedPageNumber = payload.LastCompletedPageNumber + 1,
                        NextLink = nextLink,
                        Status = nextLink is null ? "done" : "running",
                    };

                    try
                    {
                        await ImportOrchestrator.ImportMicrosoftPageAsync(connection, payload.RunFolder, resource, document.RootElement, cancellationToken);
                        await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Running,
                            Serialize(checkpointPayload), null, cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                        payload = checkpointPayload;
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        logger.LogError(ex, "Failed to import Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
                        await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Faulted, Serialize(payload),
                            DirectImportRunStore.SerializeError(ex), cancellationToken);
                        logger.LogWarning("Microsoft import run {RunId} ended in {State}: pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.",
                            runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                        return runId;
                    }
                }
                else
                {
                    var checkpointPayload = payload with
                    {
                        LastCompletedPageNumber = payload.LastCompletedPageNumber + 1,
                        NextLink = nextLink,
                        Status = nextLink is null ? "done" : "running",
                    };

                    await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Running,
                        Serialize(checkpointPayload), null, cancellationToken);
                    payload = checkpointPayload;
                }

                logger.LogInformation("Imported Microsoft page {PageNumber} with {ItemCount} item(s); next page {NextPage}.",
                    pageNumber, itemCount, nextLink is null ? "complete" : "pending");

                requestUrl = nextLink;
            }

            if (!MicrosoftDownloader.TryAdvanceCalendarSlice(payload, out string? nextSliceUrl))
            {
                break;
            }

            // CalendarView is windowed, so the worker rolls the source window forward only after the current page chain is exhausted.
            logger.LogDebug("Advancing Microsoft calendar slice to {Start} through {End}.",
                payload.CalendarSliceStartDateTime, payload.CalendarSliceEndDateTime);
            payload.NextLink = nextSliceUrl;
            payload.Status = "running";
            await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Running, Serialize(payload), null, cancellationToken);
        }

        payload.Status = "done";
        payload.CompletedAtUtc = DateTime.UtcNow;
        payload.NextLink = null;
        await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Completed, Serialize(payload), null, cancellationToken);
        logger.LogInformation("Completed Microsoft import run {RunId}: state={State}, pages={PageCount}, completedAtUtc={CompletedAtUtc}.",
            runId, DirectImportRunState.Completed, payload.LastCompletedPageNumber, payload.CompletedAtUtc);
        return runId;
    }

    private async Task<(Guid RunId, MicrosoftRun Payload)> InitializeRunAsync(SqliteConnection connection, MicrosoftDownloadResource resource, string runType,
        DirectImportMode mode, Guid? resumeRunId, DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        if (mode == DirectImportMode.Resume)
        {
            // Resume mode restores the stored payload first so the worker continues from the last persisted checkpoint.
            var existingRun = resumeRunId.HasValue
                ? await DirectImportRunStore.LoadAsync(connection, resumeRunId.Value, cancellationToken)
                : await DirectImportRunStore.LoadLatestAsync(connection, runType,
                    [DirectImportRunState.Running, DirectImportRunState.Faulted], cancellationToken);

            if (existingRun is null)
            {
                throw new InvalidOperationException($"No resumable run was found for type '{runType}'.");
            }

            var payload = Deserialize(existingRun.PayloadJson);
            await DirectImportRunStore.UpdateAsync(connection, existingRun.Id, DirectImportRunState.Running, Serialize(payload), null, cancellationToken);
            return (existingRun.Id, payload);
        }

        var newPayload = mode == DirectImportMode.Incremental
            ? await CreateIncrementalPayloadAsync(connection, resource, runType, fromTimestampUtc, cancellationToken)
            : CreateFullPayload(resource, filter: null, start: null, end: null);

        var createdRun = await DirectImportRunStore.CreateAsync(connection, runType, Serialize(newPayload), cancellationToken);
        return (createdRun.Id, newPayload);
    }

    private async Task<MicrosoftRun> CreateIncrementalPayloadAsync(SqliteConnection connection, MicrosoftDownloadResource resource, string runType,
        DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        DateTime baselineUtc;
        if (fromTimestampUtc.HasValue)
        {
            baselineUtc = DateTime.NormalizeToUtc(fromTimestampUtc.Value);
        }
        else
        {
            var completedRun = await DirectImportRunStore.LoadLatestAsync(connection, runType, [DirectImportRunState.Completed], cancellationToken);
            if (completedRun is null)
            {
                return CreateFullPayload(resource, filter: null, start: null, end: null);
            }

            baselineUtc = Deserialize(completedRun.PayloadJson).StartedAtUtc;
        }

        if (resource == MicrosoftDownloadResource.Calendar)
        {
            var nowUtc = DateTime.UtcNow;
            var end = GetEndOfDayUtc(nowUtc);
            var start = baselineUtc.ToUniversalTime().AddDays(-30);
            return CreateFullPayload(resource, filter: null, start, end);
        }

        string filter = $"lastModifiedDateTime ge {baselineUtc.ToUniversalTime():O}";
        return CreateFullPayload(resource, filter, start: null, end: null);
    }

    private MicrosoftRun CreateFullPayload(MicrosoftDownloadResource resource, string? filter, DateTime? start, DateTime? end)
    {
        string tenantId = options.Value.TenantId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:TenantId' configuration.");
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);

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

        var sliceStart = start;
        var sliceEnd = end;
        if (resourceDefinition.ManifestName == "calendar")
        {
            // Start with the newest calendar slice that still fits the configured source window.
            (sliceStart, sliceEnd) = GetInitialCalendarSlice(start!.Value, end!.Value);
        }

        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");
        string? sliceStartIso = sliceStart?.ToUniversalTime().ToString("O");
        string? sliceEndIso = sliceEnd?.ToUniversalTime().ToString("O");
        string normalizedFilter = string.IsNullOrWhiteSpace(filter) ? null! : filter;
        string select = resourceDefinition.DefaultSelect;

        return new MicrosoftRun
        {
            Status = "running",
            Resource = resourceDefinition.ManifestName,
            EndpointSegment = resourceDefinition.EndpointSegment,
            UserId = userId,
            TenantId = tenantId,
            OutputRoot = "direct://raw",
            ResourceRoot = "direct://raw",
            RunFolder = $"run://{Guid.NewGuid():D}",
            Filter = string.IsNullOrWhiteSpace(filter) ? null : filter,
            StartDateTime = startIso,
            EndDateTime = endIso,
            CalendarSliceStartDateTime = sliceStartIso,
            CalendarSliceEndDateTime = sliceEndIso,
            Select = select,
            NextLink = MicrosoftRunFactory.BuildMicrosoftUrl(userId, resourceDefinition.ManifestName,
                resourceDefinition.EndpointSegment, select, normalizedFilter, sliceStartIso, sliceEndIso, DefaultPageSize),
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTime.UtcNow,
            PageSize = DefaultPageSize,
        };
    }

    private static MicrosoftRun Deserialize(string payloadJson) =>
        JsonSerializer.Deserialize<MicrosoftRun>(payloadJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize Microsoft run payload.");

    private static string Serialize(MicrosoftRun payload) => JsonSerializer.Serialize(payload, JsonOptions);

    private static async Task EnsureForeignKeysAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string BuildRunType(MicrosoftDownloadResource resource) => $"Microsoft/{resource.ToString().ToLowerInvariant()}";

    private static DateTime GetEndOfDayUtc(DateTime value) =>
        DateTime.SpecifyKind(value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

    private static (DateTime SliceStart, DateTime SliceEnd) GetInitialCalendarSlice(DateTime start, DateTime end)
    {
        const int maxCalendarSpanDays = 1825;

        var sliceEnd = end;
        var sliceStart = sliceEnd.AddDays(-maxCalendarSpanDays);
        if (sliceStart < start)
        {
            sliceStart = start;
        }

        return (sliceStart, sliceEnd);
    }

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