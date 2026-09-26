using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Imports LinkedIn connector pages directly into raw tables while persisting run state in the raw database.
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
    /// Runs one direct LinkedIn import worker.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="mode">The worker initialization mode.</param>
    /// <param name="resumeRunId">The optional run identifier to resume.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> RunAsync(LinkedInImportResource resource, ImportMode mode, Guid? resumeRunId = null,
        DateTime? fromTimestampUtc = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting direct LinkedIn {Mode} import worker for {Resource}.", mode, resource);

        string runType = BuildRunType(resource);
        string resourceName = GetManifestName(resource);
        var (runId, details) = await InitializeRunAsync(runType, mode, resumeRunId, fromTimestampUtc, cancellationToken);

        // Resume work page-by-page so the persisted run state can be advanced after every successful page import.
        try
        {
            if (details.NextStart.HasValue)
            {
                await foreach (var page in pageClient.GetPagesAsync(resource, resumeFrom: details.NextStart.Value, cancellationToken))
                {
                    int currentStart = details.NextStart ?? page.NextStart ?? 0;
                    int pageNumber = details.LastCompletedPageNumber + 1;
                    logger.LogDebug("Downloading LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start}.", mode, resource, pageNumber, currentStart);
                    int importedItemCount = 0;

                    if (page.ItemCount > 0)
                    {
                        using var document = JsonDocument.Parse(page.Json);
                        int unfilterableItemCount = 0;
                        using var filteredDocument = details.FromTimestampUtc.HasValue
                            ? FilterPageByTimestamp(document.RootElement, resource, details.FromTimestampUtc.Value, out unfilterableItemCount)
                            : null;
                        var importRoot = filteredDocument?.RootElement ?? document.RootElement;

                        if (unfilterableItemCount > 0)
                        {
                            logger.LogWarning(
                                "Kept {ItemCount} LinkedIn {Resource} item(s) without a usable source date during incremental filtering for run {RunId}.",
                                unfilterableItemCount, resource, runId);
                        }

                        await rawRepository.BeginTransactionAsync(cancellationToken);
                        var checkpointDetails = details with
                        {
                            LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                            NextStart = page.IsDone ? null : page.NextStart,
                        };

                        try
                        {
                            // Commit the raw import and the next cursor together so resume always starts from durable data.
                            importedItemCount = await rawRepository.ImportLinkedInPageAsync(CreateRunReference(runId), resourceName, importRoot, cancellationToken);
                            await rawRepository.UpdateRunAsync(runId, ImportRunState.Running.ToString(),
                                Serialize(checkpointDetails), null, cancellationToken);
                            await rawRepository.CommitTransactionAsync(cancellationToken);
                            details = checkpointDetails;
                        }
                        catch (Exception ex)
                        {
                            // Roll back the page write first, then persist the last successful checkpoint and provider error details.
                            await rawRepository.RollbackTransactionAsync(cancellationToken);
                            logger.LogError(ex,
                                "Failed to import LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                                mode, resource, pageNumber, currentStart, runId);
                            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), Serialize(details),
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
                            Serialize(checkpointDetails), null, cancellationToken);
                        details = checkpointDetails;
                    }

                    logger.LogInformation(
                        "Processed LinkedIn {Resource} page {PageNumber} with {DownloadedItemCount} downloaded item(s) and {ImportedItemCount} imported item(s); next start {NextStart}.",
                        resource, pageNumber, page.ItemCount, importedItemCount, details.NextStart?.ToString() ?? "complete");
                }
            }
        }
        catch (Exception ex)
        {
            // Persist the pre-page checkpoint on download failure because no new page content was imported.
            int currentStart = details.NextStart ?? 0;
            int pageNumber = details.LastCompletedPageNumber + 1;
            logger.LogError(ex,
                "Failed to download LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                mode, resource, pageNumber, currentStart, runId);
            await rawRepository.UpdateRunAsync(runId, ImportRunState.Faulted.ToString(), Serialize(details),
                SerializeRunError(ex), cancellationToken);
            logger.LogWarning("LinkedIn import run {RunId} ended in {State} after {PageCount} page(s).",
                runId, ImportRunState.Faulted, details.LastCompletedPageNumber);
            return runId;
        }

        // Clear the cursor on completion so the completed run cannot be resumed as if more pages were pending.
        details.NextStart = null;
        await rawRepository.UpdateRunAsync(runId, ImportRunState.Completed.ToString(), Serialize(details), null, cancellationToken);
        logger.LogInformation("Completed LinkedIn import run {RunId} in {State} after {PageCount} page(s).",
            runId, ImportRunState.Completed, details.LastCompletedPageNumber);
        return runId;
    }

    /// <summary>
    /// Restores or creates the provider-specific details record that backs one direct LinkedIn run.
    /// </summary>
    private async Task<(Guid RunId, LinkedInImportDetails Details)> InitializeRunAsync(string runType, ImportMode mode,
        Guid? resumeRunId, DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        if (mode == ImportMode.Resume)
        {
            // Resume mode restores the stored details first so the worker continues exactly where the last checkpoint stopped.
            var existingRun = resumeRunId.HasValue
                ? await rawRepository.LoadRunAsync(resumeRunId.Value, cancellationToken)
                : await rawRepository.LoadLatestRunAsync(runType,
                    [ImportRunState.Running.ToString(), ImportRunState.Faulted.ToString()], cancellationToken);

            if (existingRun is null)
            {
                throw new InvalidOperationException($"No resumable run was found for type '{runType}'.");
            }

            var details = Deserialize(existingRun.DetailsJson);
            await rawRepository.UpdateRunAsync(existingRun.Id, ImportRunState.Running.ToString(), Serialize(details), null, cancellationToken);
            return (existingRun.Id, details);
        }

        // Fresh incremental runs retain their baseline while every LinkedIn resource starts at the first page.
        var newDetails = mode == ImportMode.Incremental
            ? await CreateIncrementalDetailsAsync(runType, fromTimestampUtc, cancellationToken)
            : CreateFullDetails();

        var createdRun = await rawRepository.CreateRunAsync(runType, Serialize(newDetails), cancellationToken);
        return (createdRun.Id, newDetails);
    }

    /// <summary>
    /// Builds the details record for an incremental LinkedIn run.
    /// </summary>
    private async Task<LinkedInImportDetails> CreateIncrementalDetailsAsync(string runType, DateTime? fromTimestampUtc,
        CancellationToken cancellationToken)
    {
        DateTime? baselineUtc = fromTimestampUtc.HasValue
            ? DateTime.NormalizeToUtc(fromTimestampUtc.Value)
            : null;

        if (!baselineUtc.HasValue)
        {
            var completedRun = await rawRepository.LoadLatestRunAsync(runType, [ImportRunState.Completed.ToString()], cancellationToken);
            if (completedRun is not null)
            {
                baselineUtc = completedRun.CreatedAtUtc;
            }
        }

        return CreateFullDetails() with { FromTimestampUtc = baselineUtc };
    }

    /// <summary>
    /// Filters a downloaded page by its record timestamps without relying on provider page order.
    /// </summary>
    private static JsonDocument FilterPageByTimestamp(JsonElement pageRoot, LinkedInImportResource resource, DateTime baselineUtc,
        out int unfilterableItemCount)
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

                if (ShouldImportSnapshot(snapshot, resource, baselineUtc, out bool hasUsableTimestamp))
                {
                    if (!hasUsableTimestamp)
                    {
                        unfilterableItemCount++;
                    }

                    continue;
                }

                snapshots.RemoveAt(index);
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

        string? normalizedDate = ParseLinkedInMessageDate(rawDate);
        if (normalizedDate is not null && DateTime.TryParse(normalizedDate, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var sentAtUtc))
        {
            hasUsableTimestamp = true;
            return sentAtUtc >= baselineUtc;
        }

        return true;
    }

    /// <summary>
    /// Builds the details record for a full LinkedIn run.
    /// </summary>
    private LinkedInImportDetails CreateFullDetails()
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:UserId' configuration.");

        return new LinkedInImportDetails
        {
            UserId = userId,
            NextStart = 0,
            LastCompletedPageNumber = 0,
        };
    }

    /// <summary>
    /// Deserializes one persisted LinkedIn direct-import details record.
    /// </summary>
    private static LinkedInImportDetails Deserialize(string detailsJson) =>
        JsonSerializer.Deserialize<LinkedInImportDetails>(detailsJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize LinkedIn direct import details.");

    /// <summary>
    /// Serializes one LinkedIn direct-import details record for persistence.
    /// </summary>
    private static string Serialize(LinkedInImportDetails details) => JsonSerializer.Serialize(details, JsonOptions);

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
    /// Normalizes a LinkedIn inbox DATE field into a strict UTC ISO timestamp string.
    /// </summary>
    private static string? ParseLinkedInMessageDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        // LinkedIn emits values like "2024-06-01 12:34:56 UTC", so normalize before exact parsing.
        string normalized = raw.Trim().Replace(" UTC", "Z").Replace(' ', 'T');
        return DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal, out var value)
            ? value.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            : raw;
    }

    /// <summary>
    /// Builds the stable provider/resource discriminator stored on the raw run row.
    /// </summary>
    private static string BuildRunType(LinkedInImportResource resource) => $"LinkedIn/{resource.ToString().ToLowerInvariant()}";

    /// <summary>
    /// Builds the raw manifest resource name for one LinkedIn import resource.
    /// </summary>
    private static string GetManifestName(LinkedInImportResource resource) => resource == LinkedInImportResource.Inbox ? "inbox" : "connections";

    /// <summary>
    /// Builds the synthetic direct-import source reference stored on imported raw rows.
    /// </summary>
    private static string CreateRunReference(Guid runId) => $"RunId={runId:D}";
}
