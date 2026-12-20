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
    /// Imports a Microsoft resource incrementally from the latest completed run, or fully when no completed run exists.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="filter">The optional OData filter to apply alongside the incremental baseline.</param>
    /// <param name="select">The optional select clause.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunAsync(MicrosoftImportResource resource, string? filter = null, string? select = null,
        CancellationToken cancellationToken = default)
    {
        var details = CreateDetails(resource, filter, select);
        var completedRun = await rawRepository.LoadLatestRunAsync(BuildRunType(resource), [ImportRunState.Completed.ToString()], cancellationToken);
        if (completedRun is not null)
        {
            var previousDetails = DeserializeDetails(completedRun.DetailsJson);
            if (resource == MicrosoftImportResource.Calendar)
            {
                details = details with { IncrementalBaselineUtc = DateTime.NormalizeToUtc(completedRun.CreatedAtUtc) };
            }
            else
            {
                details = details with
                {
                    IncrementalBaselineUtc = previousDetails.MaxSourceTimestampUtc,
                    MaxSourceTimestampUtc = previousDetails.MaxSourceTimestampUtc,
                };
            }
        }

        var run = await rawRepository.CreateRunAsync(BuildRunType(resource), SerializeDetails(details), cancellationToken);
        return await ImportPagesAsync(resource, run.Id, run.CreatedAtUtc, details, cancellationToken);
    }

    /// <summary>
    /// Imports every page for a Microsoft resource without applying an incremental baseline.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="filter">The optional OData filter.</param>
    /// <param name="select">The optional select clause.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunFullAsync(MicrosoftImportResource resource, string? filter = null, string? select = null,
        CancellationToken cancellationToken = default)
    {
        var details = CreateDetails(resource, filter, select);
        var run = await rawRepository.CreateRunAsync(BuildRunType(resource), SerializeDetails(details), cancellationToken);
        return await ImportPagesAsync(resource, run.Id, run.CreatedAtUtc, details, cancellationToken);
    }

    /// <summary>
    /// Resumes a Microsoft import using its persisted request and cursor.
    /// </summary>
    /// <param name="resource">The Microsoft resource being resumed.</param>
    /// <param name="resumeRunId">The optional run identifier; when omitted, the latest resumable run is selected.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    /// <remarks>
    /// The original filter and baseline are restored from the run; its creation time anchors implicit calendar window bounds.
    /// </remarks>
    public async Task<Guid> ResumeAsync(MicrosoftImportResource resource, Guid? resumeRunId = null, CancellationToken cancellationToken = default)
    {
        string runType = BuildRunType(resource);
        var run = resumeRunId.HasValue
            ? await rawRepository.LoadRunAsync(resumeRunId.Value, cancellationToken)
            : await rawRepository.LoadLatestRunAsync(runType,
                [ImportRunState.Running.ToString(), ImportRunState.Faulted.ToString()], cancellationToken);
        if (run is null || run.Type != runType || run.State is not (nameof(ImportRunState.Running) or nameof(ImportRunState.Faulted)))
        {
            throw new InvalidOperationException($"No resumable run was found for type '{runType}'.");
        }

        var details = DeserializeDetails(run.DetailsJson);
        if (details.LastCompletedPageNumber > 0 && string.IsNullOrWhiteSpace(details.ContinuationToken))
        {
            throw new InvalidOperationException("Microsoft resume runs require a continuation token after at least one persisted page.");
        }

        await rawRepository.UpdateRunAsync(run.Id, ImportRunState.Running.ToString(), SerializeDetails(details), null, cancellationToken);
        return await ImportPagesAsync(resource, run.Id, run.CreatedAtUtc, details, cancellationToken);
    }

    #region Prepare

    /// <summary>
    /// Creates request details shared by fresh full and incremental Microsoft runs.
    /// </summary>
    private MicrosoftImportDetails CreateDetails(MicrosoftImportResource resource, string? filter, string? select)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);
        string? normalizedFilter = string.IsNullOrWhiteSpace(filter) ? null : filter;

        if (resource == MicrosoftImportResource.Calendar)
        {
            _ = ImportFilterHelper.ParseMicrosoftCalendarWindow(normalizedFilter);
        }

        string effectiveSelect = string.IsNullOrWhiteSpace(select) ? resourceDefinition.DefaultSelect : select;

        return new MicrosoftImportDetails
        {
            UserId = userId,
            Filter = normalizedFilter,
            Select = effectiveSelect,
            ContinuationToken = null,
            LastCompletedPageNumber = 0,
            PageSize = DefaultPageSize,
        };
    }

    /// <summary>
    /// Identifies the source table shared by import, conversion and cleanup.
    /// </summary>
    private static string BuildRunType(MicrosoftImportResource resource) => resource switch
    {
        MicrosoftImportResource.Email => "MicrosoftEmail",
        MicrosoftImportResource.Calendar => "MicrosoftEvent",
        MicrosoftImportResource.Contacts => "MicrosoftContact",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    #endregion

    #region Import

    /// <summary>
    /// Imports all remaining pages for a prepared run and persists each page with its checkpoint.
    /// </summary>
    private async Task<Guid> ImportPagesAsync(MicrosoftImportResource resource, Guid runId, DateTime runCreatedAtUtc, MicrosoftImportDetails details,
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
                        MaxSourceTimestampUtc = GetMaxSourceTimestampUtc(resource, document.RootElement, details.MaxSourceTimestampUtc),
                    };
                    await rawRepository.BeginTransactionAsync(cancellationToken);

                    try
                    {
                        // Store the imported data and its next cursor atomically so resume cannot skip an uncommitted page.
                        checkpointDetails.ImportedItemCount += await rawRepository.ImportMicrosoftPageAsync(
                            CreateRunReference(runId), resourceName, document.RootElement, cancellationToken);
                        await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                            SerializeDetails(checkpointDetails), null, cancellationToken);
                        await rawRepository.CommitTransactionAsync(cancellationToken);
                        details = checkpointDetails;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        // Roll back the uncommitted page before propagating shutdown.
                        await rawRepository.RollbackTransactionAsync(CancellationToken.None);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // Roll back the raw write first, then persist the last known-good checkpoint plus the provider error details.
                        await rawRepository.RollbackTransactionAsync(cancellationToken);
                        logger.LogError(ex, "Failed to import Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
                        await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), SerializeDetails(details),
                            SerializeRunError(ex), cancellationToken);
                        logger.LogWarning("Microsoft import run {RunId} ended in {State} after {PageCount} page(s).",
                            runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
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

                    await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                        SerializeDetails(checkpointDetails), null, cancellationToken);
                    details = checkpointDetails;
                }

                logger.LogInformation("Imported Microsoft page {PageNumber} with {ItemCount} item(s); next page {NextPage}.",
                    pageNumber, page.ItemCount, page.ContinuationToken is null ? "complete" : "pending");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Preserve the last committed checkpoint on requested shutdown.
            throw;
        }
        catch (Exception ex)
        {
            // Preserve the last successful checkpoint when page processing fails outside the transactional write handler.
            int pageNumber = details.LastCompletedPageNumber + 1;
            logger.LogError(ex, "Failed while processing Microsoft {Resource} page {PageNumber} for run {RunId}.", resource, pageNumber, runId);
            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), SerializeDetails(details),
                SerializeRunError(ex), cancellationToken);
            logger.LogWarning("Microsoft import run {RunId} ended in {State} after {PageCount} page(s).",
                runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
            return runId;
        }

        // Clear the cursor on completion so resume cannot restart a run that has already fully finished.
        details.ContinuationToken = null;
        await rawRepository.UpdateRunAsync(runId, ImportRunState.Completed.ToString(), SerializeDetails(details), null, cancellationToken);
        logger.LogInformation("Completed Microsoft import run {RunId} in {State} after {PageCount} page(s).",
            runId, ImportRunState.Completed, details.LastCompletedPageNumber);
        return runId;
    }

    /// <summary>
    /// Creates the page stream from the persisted request, resuming from its cursor when present.
    /// </summary>
    private IAsyncEnumerable<MicrosoftPageResult> CreatePageStream(MicrosoftImportResource resource, DateTime runCreatedAtUtc, MicrosoftImportDetails details,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(details.ContinuationToken))
        {
            return pageClient.GetPagesAsync(details.ContinuationToken, cancellationToken);
        }

        if (resource == MicrosoftImportResource.Calendar)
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

    private DateTime? GetMaxSourceTimestampUtc(MicrosoftImportResource resource, JsonElement root, DateTime? previousMaxUtc)
    {
        if (resource == MicrosoftImportResource.Calendar)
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
    /// Builds the synthetic import source reference stored on imported raw rows.
    /// </summary>
    private static string CreateRunReference(Guid runId) => $"RunId={runId:D}";

    /// <summary>
    /// Computes the final UTC instant of the calendar day containing the supplied time.
    /// </summary>
    private static DateTime GetEndOfDayUtc(DateTime value) =>
        DateTime.SpecifyKind(value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

    /// <summary>
    /// Maps one Microsoft resource enum to its manifest name, endpoint, and default select clause.
    /// </summary>
    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftImportResource resource)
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
            MicrosoftImportResource.Email => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            MicrosoftImportResource.Calendar => new MicrosoftResourceDefinition("calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);

    #endregion
}
