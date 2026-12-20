using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Imports LinkedIn connector pages into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class LinkedInImportWorker(IEvelynRawRepositoryForImport rawRepository, LinkedInDmaPageClient pageClient,
    IOptions<LinkedInConnectorOptions> options, ILogger<LinkedInImportWorker> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Imports a LinkedIn resource incrementally from the latest completed run, or fully when no completed run exists.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="filter">The optional resource-specific client-side filter.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunAsync(LinkedInImportResource resource, string? filter = null, CancellationToken cancellationToken = default)
    {
        var details = CreateDetails(resource, filter);
        var completedRun = await rawRepository.LoadLatestRunAsync(BuildRunType(resource), [ImportRunState.Completed.ToString()], cancellationToken);
        if (completedRun is not null)
        {
            var previousMaxUtc = DeserializeDetails(completedRun.DetailsJson).MaxSourceTimestampUtc;
            details = details with { IncrementalBaselineUtc = previousMaxUtc, MaxSourceTimestampUtc = previousMaxUtc };
        }

        var run = await rawRepository.CreateRunAsync(BuildRunType(resource), SerializeDetails(details), cancellationToken);
        return await ImportPagesAsync(resource, run.Id, details, cancellationToken);
    }

    /// <summary>
    /// Imports every page for a LinkedIn resource without applying an incremental baseline.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="filter">The optional resource-specific client-side filter.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunFullAsync(LinkedInImportResource resource, string? filter = null, CancellationToken cancellationToken = default)
    {
        var details = CreateDetails(resource, filter);
        var run = await rawRepository.CreateRunAsync(BuildRunType(resource), SerializeDetails(details), cancellationToken);
        return await ImportPagesAsync(resource, run.Id, details, cancellationToken);
    }

    /// <summary>
    /// Resumes a LinkedIn import using its persisted baseline and page cursor.
    /// </summary>
    /// <param name="resource">The LinkedIn resource being resumed.</param>
    /// <param name="resumeRunId">The optional run identifier; when omitted, the latest resumable run is selected.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    /// <remarks>The baseline and page cursor are restored from the run and cannot be changed.</remarks>
    public async Task<Guid> ResumeAsync(LinkedInImportResource resource, Guid? resumeRunId = null, CancellationToken cancellationToken = default)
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
        _ = ImportFilterHelper.ParseLinkedInFilter(details.Filter, resource);
        await rawRepository.UpdateRunAsync(run.Id, ImportRunState.Running.ToString(), SerializeDetails(details), null, cancellationToken);
        return await ImportPagesAsync(resource, run.Id, details, cancellationToken);
    }

    #region Prepare

    /// <summary>
    /// Creates provider details for a new LinkedIn run at the first page.
    /// </summary>
    private LinkedInImportDetails CreateDetails(LinkedInImportResource resource, string? filter)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:UserId' configuration.");
        string? normalizedFilter = string.IsNullOrWhiteSpace(filter) ? null : filter;
        _ = ImportFilterHelper.ParseLinkedInFilter(normalizedFilter, resource);

        return new LinkedInImportDetails
        {
            UserId = userId,
            Filter = normalizedFilter,
            NextStart = 0,
            LastCompletedPageNumber = 0,
        };
    }

    /// <summary>
    /// Identifies the source table shared by import, conversion and cleanup.
    /// </summary>
    private static string BuildRunType(LinkedInImportResource resource) => resource switch
    {
        LinkedInImportResource.Inbox => "LinkedInMessage",
        LinkedInImportResource.Connections => "LinkedInConnection",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    #endregion

    #region Import

    /// <summary>
    /// Imports every remaining LinkedIn page and persists each page with its cursor checkpoint.
    /// </summary>
    private async Task<Guid> ImportPagesAsync(LinkedInImportResource resource, Guid runId, LinkedInImportDetails details,
        CancellationToken cancellationToken)
    {
        string resourceName = GetManifestName(resource);
        var filter = ImportFilterHelper.ParseLinkedInFilter(details.Filter, resource);
        logger.LogDebug("Starting LinkedIn import worker for {Resource}.", resource);

        // Process one page at a time so progress remains durable if a later page fails.
        try
        {
            if (details.NextStart.HasValue)
            {
                await foreach (var page in pageClient.GetPagesAsync(resource, resumeFrom: details.NextStart.Value, cancellationToken))
                {
                    int currentStart = details.NextStart ?? page.NextStart ?? 0;
                    int pageNumber = details.LastCompletedPageNumber + 1;
                    logger.LogDebug("Downloading LinkedIn {Resource} page {PageNumber} starting at {Start}.", resource, pageNumber, currentStart);
                    int importedItemCount = 0;

                    if (page.ItemCount > 0)
                    {
                        using var document = JsonDocument.Parse(page.Json);
                        int unfilterableItemCount = 0;
                        using var filteredDocument = filter is not null || details.IncrementalBaselineUtc.HasValue
                            ? FilterPage(document.RootElement, resource, filter, details.IncrementalBaselineUtc, out unfilterableItemCount)
                            : null;
                        var importRoot = filteredDocument?.RootElement ?? document.RootElement;

                        if (unfilterableItemCount > 0)
                        {
                            logger.LogWarning(
                                "Kept {ItemCount} LinkedIn {Resource} item(s) without a usable source date during incremental filtering for run {RunId}.",
                                unfilterableItemCount, resource, runId);
                        }

                        var checkpointDetails = details with
                        {
                            LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                            NextStart = page.IsDone ? null : page.NextStart,
                            MaxSourceTimestampUtc = GetMaxSourceTimestampUtc(resource, importRoot, details.MaxSourceTimestampUtc),
                        };
                        await rawRepository.BeginTransactionAsync(cancellationToken);

                        try
                        {
                            // Commit the raw import and the next cursor together so resume always starts from durable data.
                            importedItemCount = await rawRepository.ImportLinkedInPageAsync(CreateRunReference(runId), resourceName, importRoot, cancellationToken);
                            checkpointDetails.ImportedItemCount += importedItemCount;
                            await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                                SerializeDetails(checkpointDetails), null, cancellationToken);
                            await rawRepository.CommitTransactionAsync(cancellationToken);
                            details = checkpointDetails;
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            // Roll back the uncommitted page before propagating requested shutdown.
                            await rawRepository.RollbackTransactionAsync(CancellationToken.None);
                            throw;
                        }
                        catch (Exception ex)
                        {
                            // Roll back the page write first, then persist the last successful checkpoint and provider error details.
                            await rawRepository.RollbackTransactionAsync(cancellationToken);
                            logger.LogError(ex,
                                "Failed to import LinkedIn {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                                resource, pageNumber, currentStart, runId);
                            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), SerializeDetails(details),
                                SerializeRunError(ex), cancellationToken);
                            logger.LogWarning("LinkedIn import run {RunId} ended in {State} after {PageCount} page(s).",
                                runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
                            return runId;
                        }
                    }
                    else
                    {
                        // Empty pages still matter because they can carry the terminal cursor state.
                        var checkpointDetails = details with
                        {
                            LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                            NextStart = page.IsDone ? null : page.NextStart,
                        };

                        await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                            SerializeDetails(checkpointDetails), null, cancellationToken);
                        details = checkpointDetails;
                    }

                    logger.LogInformation(
                        "Processed LinkedIn {Resource} page {PageNumber} with {DownloadedItemCount} downloaded item(s) and {ImportedItemCount} imported item(s); next start {NextStart}.",
                        resource, pageNumber, page.ItemCount, importedItemCount, details.NextStart?.ToString() ?? "complete");
                }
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
            int currentStart = details.NextStart ?? 0;
            int pageNumber = details.LastCompletedPageNumber + 1;
            logger.LogError(ex,
                "Failed while processing LinkedIn {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                resource, pageNumber, currentStart, runId);
            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), SerializeDetails(details),
                SerializeRunError(ex), cancellationToken);
            logger.LogWarning("LinkedIn import run {RunId} ended in {State} after {PageCount} page(s).",
                runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
            return runId;
        }

        // Clear the cursor on completion so the completed run cannot be resumed as if more pages were pending.
        details.NextStart = null;
        await rawRepository.UpdateRunAsync(runId, ImportRunState.Completed.ToString(), SerializeDetails(details), null, cancellationToken);
        logger.LogInformation("Completed LinkedIn import run {RunId} in {State} after {PageCount} page(s).",
            runId, ImportRunState.Completed, details.LastCompletedPageNumber);
        return runId;
    }

    /// <summary>
    /// Filters downloaded snapshots by configured predicates and the incremental baseline.
    /// </summary>
    private static JsonDocument FilterPage(JsonElement pageRoot, LinkedInImportResource resource, LinkedInImportFilter? filter,
        DateTime? baselineUtc, out int unfilterableItemCount)
    {
        if (JsonNode.Parse(pageRoot.GetRawText()) is not JsonObject page || page["elements"] is not JsonArray elements)
        {
            throw new JsonException("LinkedIn page responses must contain an elements array.");
        }

        unfilterableItemCount = 0;
        foreach (var elementNode in elements)
        {
            if (elementNode is not JsonObject element)
            {
                throw new JsonException("LinkedIn page elements must be JSON objects.");
            }

            if (!element.TryGetPropertyValue("snapshotData", out var snapshotNode))
            {
                continue;
            }

            if (snapshotNode is not JsonArray snapshots)
            {
                throw new JsonException("LinkedIn snapshotData values must be arrays.");
            }

            for (int index = snapshots.Count - 1; index >= 0; index--)
            {
                if (snapshots[index] is not JsonObject snapshot)
                {
                    throw new JsonException("LinkedIn snapshot records must be JSON objects.");
                }

                bool shouldImport = filter is null || ImportFilterHelper.MatchesLinkedInFilter(filter, snapshot);
                if (baselineUtc.HasValue)
                {
                    bool meetsIncrementalBaseline = ShouldImportSnapshot(snapshot, resource, baselineUtc.Value, out bool hasUsableTimestamp);
                    if (shouldImport && meetsIncrementalBaseline && !hasUsableTimestamp)
                    {
                        unfilterableItemCount++;
                    }

                    shouldImport &= meetsIncrementalBaseline;
                }

                if (!shouldImport)
                {
                    snapshots.RemoveAt(index);
                }
            }
        }

        return JsonDocument.Parse(page.ToJsonString());
    }

    /// <summary>
    /// Determines whether one snapshot meets an incremental baseline, retaining snapshots whose dates cannot be compared safely.
    /// </summary>
    private static bool ShouldImportSnapshot(JsonObject snapshot, LinkedInImportResource resource, DateTime baselineUtc,
        out bool hasUsableTimestamp)
    {
        hasUsableTimestamp = false;
        string dateProperty = resource == LinkedInImportResource.Inbox ? "DATE" : "Connected On";
        if (snapshot[dateProperty] is not JsonValue value || !value.TryGetValue<string>(out string? rawDate) ||
            string.IsNullOrWhiteSpace(rawDate))
        {
            return true;
        }

        if (resource == LinkedInImportResource.Connections)
        {
            if (DateOnly.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
            {
                hasUsableTimestamp = true;
                // LinkedIn supplies a day but no time, so include the whole baseline day.
                return connectedOn >= DateOnly.FromDateTime(baselineUtc);
            }

            return true;
        }

        if (ImportFilterHelper.TryParseLinkedInMessageTimestampUtc(rawDate, out var sentAtUtc))
        {
            hasUsableTimestamp = true;
            return sentAtUtc >= baselineUtc;
        }

        return true;
    }

    /// <summary>
    /// Computes the greatest timestamp among imported snapshots without relying on page order.
    /// </summary>
    private static DateTime? GetMaxSourceTimestampUtc(LinkedInImportResource resource, JsonElement root, DateTime? previousMaxUtc)
    {
        var maximumUtc = previousMaxUtc;
        foreach (var element in root.GetProperty("elements").EnumerateArray())
        {
            if (!element.TryGetProperty("snapshotData", out var snapshots))
            {
                continue;
            }

            foreach (var snapshot in snapshots.EnumerateArray())
            {
                string key = resource == LinkedInImportResource.Connections ? "URL" : "CONVERSATION ID";
                if (!snapshot.TryGetProperty(key, out var identifier) || identifier.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(identifier.GetString()))
                {
                    continue;
                }

                string dateKey = resource == LinkedInImportResource.Connections ? "Connected On" : "DATE";
                if (!snapshot.TryGetProperty(dateKey, out var date) || date.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string? rawDate = date.GetString();
                DateTime timestampUtc;
                if (resource == LinkedInImportResource.Connections)
                {
                    if (!DateOnly.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
                    {
                        continue;
                    }

                    timestampUtc = DateTime.SpecifyKind(connectedOn.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
                }
                else if (!ImportFilterHelper.TryParseLinkedInMessageTimestampUtc(rawDate, out timestampUtc))
                {
                    continue;
                }

                if (!maximumUtc.HasValue || timestampUtc > maximumUtc.Value)
                {
                    maximumUtc = timestampUtc;
                }
            }
        }

        return maximumUtc;
    }

    /// <summary>
    /// Deserializes one persisted LinkedIn import details record.
    /// </summary>
    private static LinkedInImportDetails DeserializeDetails(string detailsJson) =>
        JsonSerializer.Deserialize<LinkedInImportDetails>(detailsJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize LinkedIn import details.");

    /// <summary>
    /// Serializes one LinkedIn import details record for persistence.
    /// </summary>
    private static string SerializeDetails(LinkedInImportDetails details) => JsonSerializer.Serialize(details, JsonOptions);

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
    /// Builds the raw manifest resource name for one LinkedIn import resource.
    /// </summary>
    private static string GetManifestName(LinkedInImportResource resource) => resource == LinkedInImportResource.Inbox ? "inbox" : "connections";

    /// <summary>
    /// Builds the synthetic import source reference stored on imported raw rows.
    /// </summary>
    private static string CreateRunReference(Guid runId) => $"RunId={runId:D}";

    #endregion
}
