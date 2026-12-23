using System.Data;
using System.Globalization;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Imports Microsoft connector pages into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class MicrosoftImportWorker(IEvelynRawRepositoryForImport rawRepository, MicrosoftGraphPageClient pageClient,
     IOptions<MicrosoftConnectorOptions> options, ILogger<MicrosoftImportWorker> logger)
{
    private const int DefaultPageSize = 200;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Continues the latest compatible unfinished import or starts from the last compatible completed baseline.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="filter">The optional OData filter to apply alongside the incremental baseline.</param>
    /// <param name="select">The optional select clause.</param>
    /// <param name="interactionMaxAge">The age limit for interactions when no explicit filter is supplied.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public Task<Guid> RunAsync(MicrosoftResource resource, string? filter = null, string? select = null,
        string? interactionMaxAge = null, CancellationToken cancellationToken = default) =>
        RunCoreAsync(resource, filter, select, interactionMaxAge, full: false, cancellationToken);

    /// <summary>
    /// Imports every page for a Microsoft resource without applying an incremental baseline.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="filter">The optional OData filter.</param>
    /// <param name="select">The optional select clause.</param>
    /// <param name="interactionMaxAge">The age limit for interactions when no explicit filter is supplied.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public Task<Guid> RunFullAsync(MicrosoftResource resource, string? filter = null, string? select = null,
        string? interactionMaxAge = null, CancellationToken cancellationToken = default) =>
        RunCoreAsync(resource, filter, select, interactionMaxAge, full: true, cancellationToken);

    /// <summary>
    /// Runs the Microsoft import from the checkpoint saved for this attempt.
    /// </summary>
    private async Task<Guid> RunCoreAsync(MicrosoftResource resource, string? filter, string? select, string? age, bool full, CancellationToken cancellationToken)
    {
        if (resource == MicrosoftResource.Contacts || !string.IsNullOrWhiteSpace(filter))
        {
            age = null;
        }
        else
        {
            filter = ImportFilterHelper.GetMicrosoftFilter(resource, age);
        }

        var request = CreateDetails(resource, filter, select) with { InteractionMaxAge = age };
        var details = request;
        // A second shutdown before the first response must leave the new run independently resumable.
        var (run, interruptedCount) = await rawRepository.CreateRunAsync(RunHelper.GetSourceType(resource), (last, completed) =>
        {
            if (!full)
            {
                details = PrepareCheckpoint(resource, request, last, completed);
            }

            return SerializeDetails(details);
        }, cancellationToken);

        if (interruptedCount > 0)
        {
            logger.LogWarning("Interrupted {InterruptedCount} earlier Microsoft {Resource} import(s) when starting run {RunId}.",
                interruptedCount, resource, run.Id);
        }

        if (details.ResumedFromRunId is { } previous)
        {
            logger.LogInformation("Continuing Microsoft {Resource} import in run {RunId} from run {PreviousRunId} after {PageCount} committed pages.",
                resource, run.Id, previous, details.LastCompletedPageNumber);
        }
        else
        {
            logger.LogInformation("Starting Microsoft {Resource} import from the first page for run {RunId}.", resource, run.Id);
        }

        return await ImportPagesAsync(resource, run.Id, details.OriginalStartedAtUtc ?? run.CreatedAtUtc, details, cancellationToken);
    }

    #region Prepare

    /// <summary>
    /// Chooses between continuing the latest attempt, using a completed baseline, and starting fresh.
    /// </summary>
    private static MicrosoftImportDetails PrepareCheckpoint(MicrosoftResource resource, MicrosoftImportDetails request, RunRecord? last, RunRecord? completed)
    {
        if (last?.State is nameof(ImportRunState.Running) or nameof(ImportRunState.Interrupted) or nameof(ImportRunState.Faulted))
        {
            var saved = DeserializeDetails(last.DetailsJson);
            if (SameAccountAndSelection(saved) && MatchesFilter(saved) && saved.PageSize == request.PageSize)
            {
                // A missing cursor alone does not prove the last page was final.
                if (saved.LastCompletedPageNumber > 0 && !saved.IsDone && string.IsNullOrWhiteSpace(saved.ContinuationToken))
                {
                    saved = RestartFromBaseline(resource, saved);
                }

                return saved with { ResumedFromRunId = last.Id, OriginalStartedAtUtc = saved.OriginalStartedAtUtc ?? last.CreatedAtUtc };
            }
        }

        if (completed is null)
        {
            return request;
        }

        // An unfiltered import covers a narrower request, but a changed filter may include previously excluded records.
        var baseline = DeserializeDetails(completed.DetailsJson);
        if (!SameAccountAndSelection(baseline) || baseline.Filter is not null && !MatchesFilter(baseline))
        {
            return request;
        }

        // Using the replacement run's start would move the calendar overlap forward by the downtime.
        return resource == MicrosoftResource.Calendar
            ? request with { IncrementalBaselineUtc = baseline.OriginalStartedAtUtc ?? completed.CreatedAtUtc }
            : request with { IncrementalBaselineUtc = baseline.MaxSourceTimestampUtc, MaxSourceTimestampUtc = baseline.MaxSourceTimestampUtc };

        bool SameAccountAndSelection(MicrosoftImportDetails saved) =>
            saved.UserId == request.UserId && saved.TenantId == request.TenantId && saved.Select == request.Select;

        // A relative age resolves to a different cutoff on each attempt. Compare the policy and retain the saved cutoff.
        bool MatchesFilter(MicrosoftImportDetails saved) => saved.InteractionMaxAge == request.InteractionMaxAge &&
            (request.InteractionMaxAge is not null || saved.Filter == request.Filter);
    }

    /// <summary>
    /// Discards partial progress because unread pages may contain items older than the maximum timestamp seen so far.
    /// </summary>
    private static MicrosoftImportDetails RestartFromBaseline(MicrosoftResource resource, MicrosoftImportDetails details) => details with
    {
        ContinuationToken = null,
        IsDone = false,
        LastCompletedPageNumber = 0,
        ImportedItemCount = 0,
        MaxSourceTimestampUtc = resource == MicrosoftResource.Calendar ? null : details.IncrementalBaselineUtc,
    };

    /// <summary>
    /// Creates request details shared by fresh full and incremental Microsoft runs.
    /// </summary>
    private MicrosoftImportDetails CreateDetails(MicrosoftResource resource, string? filter, string? select)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);
        string? normalizedFilter = string.IsNullOrWhiteSpace(filter) ? null : filter;

        if (resource == MicrosoftResource.Calendar)
        {
            _ = ImportFilterHelper.ParseMicrosoftCalendarWindow(normalizedFilter);
        }

        string effectiveSelect = string.IsNullOrWhiteSpace(select) ? resourceDefinition.DefaultSelect : select;

        return new MicrosoftImportDetails
        {
            UserId = userId,
            TenantId = options.Value.Credential.TenantId,
            Filter = normalizedFilter,
            Select = effectiveSelect,
            ContinuationToken = null,
            LastCompletedPageNumber = 0,
            PageSize = DefaultPageSize,
        };
    }

    #endregion

    #region Import

    /// <summary>
    /// Imports all remaining pages for a prepared run and persists each page with its checkpoint.
    /// </summary>
    private async Task<Guid> ImportPagesAsync(MicrosoftResource resource, Guid runId, DateTime runCreatedAtUtc, MicrosoftImportDetails details,
        CancellationToken cancellationToken)
    {
        string resourceName = GetResourceDefinition(resource).ManifestName;
        logger.LogDebug("Starting Microsoft import worker for {Resource}.", resource);
        try
        {
            var pages = CreatePageStream(resource, runCreatedAtUtc, details, cancellationToken);

            await foreach (var page in pages)
            {
                int pageNumber = details.LastCompletedPageNumber + 1;
                logger.LogDebug("Downloading Microsoft {Resource} page {PageNumber}.", resource, pageNumber);

                if (page.ItemCount > 0)
                {
                    // Reuse the parsed response for the raw write.
                    using var document = JsonDocument.Parse(page.Json);
                    var checkpointDetails = details with
                    {
                        LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                        ContinuationToken = page.ContinuationToken,
                        IsDone = page.IsDone,
                        MaxSourceTimestampUtc = GetMaxSourceTimestampUtc(resource, document.RootElement, details.MaxSourceTimestampUtc),
                    };
                    await rawRepository.BeginTransactionAsync(cancellationToken);

                    try
                    {
                        // Store the imported data and its next cursor atomically so resume cannot skip an uncommitted page.
                        checkpointDetails.ImportedItemCount += await rawRepository.ImportMicrosoftPageAsync(
                            RunHelper.CreateRunReference(runId), resourceName, document.RootElement, cancellationToken);
                        await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                            SerializeDetails(checkpointDetails), lastErrorResponseJson: null, cancellationToken);
                    }
                    catch
                    {
                        await rawRepository.RollbackTransactionAsync(CancellationToken.None);
                        throw;
                    }

                    await rawRepository.CommitTransactionAsync(cancellationToken);
                    details = checkpointDetails;
                }
                else
                {
                    // Even empty pages can advance the provider cursor, so checkpoint them too.
                    var checkpointDetails = details with
                    {
                        LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                        ContinuationToken = page.ContinuationToken,
                        IsDone = page.IsDone,
                    };

                    await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                        SerializeDetails(checkpointDetails), lastErrorResponseJson: null, cancellationToken);
                    details = checkpointDetails;
                }

                logger.LogInformation("Imported Microsoft {Resource} page {PageNumber} for run {RunId} with {ItemCount} item(s).",
                    resource, pageNumber, runId, page.ItemCount);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await rawRepository.UpdateRunAsync(runId, nameof(ImportRunState.Interrupted), SerializeDetails(details),
                lastErrorResponseJson: null, CancellationToken.None);
            logger.LogInformation("Canceled Microsoft {Resource} run {RunId} after {PageCount} committed pages.",
                resource, runId, details.LastCompletedPageNumber);
            throw;
        }
        catch (DBConcurrencyException)
        {
            logger.LogError("Another import interrupted Microsoft {Resource} run {RunId}.", resource, runId);
            throw;
        }
        catch (Exception ex)
        {
            int pageNumber = details.LastCompletedPageNumber + 1;
            logger.LogError("Microsoft {Resource} page {PageNumber} failed for run {RunId} with {ErrorType}.", resource, pageNumber, runId, ex.GetType().Name);
            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), SerializeDetails(details),
                SerializeRunError(ex), CancellationToken.None);
            logger.LogWarning("Microsoft import run {RunId} ended in {State} after {PageCount} page(s).",
                runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
            return runId;
        }

        // Timestamp completion after the final commit so cleanup cannot count a conversion that missed the last page.
        details.ContinuationToken = null;
        await rawRepository.UpdateRunAsync(runId, ImportRunState.Completed.ToString(), SerializeDetails(details),
            lastErrorResponseJson: null, CancellationToken.None);
        logger.LogInformation("Completed Microsoft import run {RunId} in {State} after {PageCount} page(s).",
            runId, ImportRunState.Completed, details.LastCompletedPageNumber);
        return runId;
    }

    /// <summary>
    /// Creates the page stream from the persisted request, resuming from its cursor when present.
    /// </summary>
    private IAsyncEnumerable<MicrosoftPageResult> CreatePageStream(MicrosoftResource resource, DateTime runCreatedAtUtc, MicrosoftImportDetails details,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(details.ContinuationToken))
        {
            return pageClient.GetPagesAsync(details.ContinuationToken, cancellationToken);
        }

        // The final page may have committed before the separate run completion update.
        if (details.LastCompletedPageNumber > 0 && details.IsDone)
        {
            return AsyncEnumerable.Empty<MicrosoftPageResult>();
        }

        if (resource == MicrosoftResource.Calendar)
        {
            // Never filter returned events by last-modified time: old future events may enter this moving window.
            var (start, end) = ResolveCalendarWindow(details.Filter, details.IncrementalBaselineUtc, runCreatedAtUtc);
            return pageClient.GetPagesAsync(resource, details.UserId, select: details.Select, startDateTime: start.ToString("O"),
                endDateTime: end.ToString("O"), pageSize: details.PageSize, cancellationToken: cancellationToken);
        }

        // Recreate incremental filters from the baseline without persisting a generated filter in the details.
        string? filter = details.Filter;
        if (details.IncrementalBaselineUtc.HasValue)
        {
            var baselineUtc = DateTime.NormalizeToUtc(details.IncrementalBaselineUtc.Value);
            string baselineFilter = $"lastModifiedDateTime ge {baselineUtc:O}";
            filter = filter is null ? baselineFilter : $"({filter}) and {baselineFilter}";
        }

        return pageClient.GetPagesAsync(resource, details.UserId, filter, details.Select, pageSize: details.PageSize,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Resolves a calendar filter against the default window and applies the incremental overlap when present.
    /// </summary>
    private static (DateTime Start, DateTime End) ResolveCalendarWindow(string? filter, DateTime? incrementalBaselineUtc, DateTime windowAsOfUtc)
    {
        var (filterStart, filterEnd) = ImportFilterHelper.ParseMicrosoftCalendarWindow(filter);
        var end = filterEnd ?? GetEndOfDayUtc(windowAsOfUtc);
        var start = filterStart ?? end.AddDays(-7300);
        if (incrementalBaselineUtc.HasValue)
        {
            var overlapStart = DateTime.NormalizeToUtc(incrementalBaselineUtc.Value).AddDays(-30);
            if (start < overlapStart)
            {
                start = overlapStart;
            }
        }

        if (start >= end)
        {
            throw new InvalidOperationException("The calendar filter and incremental window do not overlap.");
        }

        return (start, end);
    }

    private DateTime? GetMaxSourceTimestampUtc(MicrosoftResource resource, JsonElement root, DateTime? previousMaxUtc)
    {
        if (resource == MicrosoftResource.Calendar)
        {
            return null;
        }

        var maximumUtc = previousMaxUtc;
        int missingTimestampCount = 0;
        if (!root.TryGetProperty("value", out var values))
        {
            return maximumUtc;
        }

        foreach (var item in values.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
            {
                continue;
            }

            if (!item.TryGetProperty("lastModifiedDateTime", out var timestamp) || timestamp.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(timestamp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                missingTimestampCount++;
                continue;
            }

            if (!maximumUtc.HasValue || parsed.UtcDateTime > maximumUtc.Value)
            {
                maximumUtc = parsed.UtcDateTime;
            }
        }

        if (missingTimestampCount > 0)
        {
            logger.LogWarning("Imported {ItemCount} Microsoft {Resource} item(s) without a usable last-modified timestamp.", missingTimestampCount, resource);
        }

        return maximumUtc;
    }

    /// <summary>
    /// Deserializes one persisted Microsoft import details record.
    /// </summary>
    private static MicrosoftImportDetails DeserializeDetails(string detailsJson) =>
        JsonSerializer.Deserialize<MicrosoftImportDetails>(detailsJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize Microsoft import details.");

    /// <summary>
    /// Serializes one Microsoft import details record for persistence.
    /// </summary>
    private static string SerializeDetails(MicrosoftImportDetails details) => JsonSerializer.Serialize(details, JsonOptions);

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
    /// Computes the final UTC instant of the calendar day containing the supplied time.
    /// </summary>
    private static DateTime GetEndOfDayUtc(DateTime value) =>
        DateTime.SpecifyKind(value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

    /// <summary>
    /// Maps one Microsoft resource enum to its manifest name, endpoint, and default select clause.
    /// </summary>
    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftResource resource)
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
            MicrosoftResource.Email => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            MicrosoftResource.Calendar => new MicrosoftResourceDefinition("calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);

    #endregion
}
