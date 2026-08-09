using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Import;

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

        if (mode == ImportMode.Incremental && resource == LinkedInImportResource.Connections)
        {
            throw new ArgumentException("Incremental LinkedIn imports are only supported for inbox.", nameof(resource));
        }

        string runType = BuildRunType(resource);
        string resourceName = GetManifestName(resource);
        var (runId, details) = await InitializeRunAsync(resource, runType, mode, resumeRunId, fromTimestampUtc, cancellationToken);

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

                    if (page.ItemCount > 0)
                    {
                        // Parse the provider details once so the same JSON document feeds the raw import and the persisted checkpoint.
                        using var document = JsonDocument.Parse(page.Json);
                        await rawRepository.BeginTransactionAsync(cancellationToken);
                        var checkpointDetails = details with
                        {
                            LastCompletedPageNumber = details.LastCompletedPageNumber + 1,
                            NextStart = page.IsDone ? null : page.NextStart,
                        };

                        try
                        {
                            // Commit the raw import and the next cursor together so resume always starts from durable data.
                            await rawRepository.ImportLinkedInPageAsync(CreateRunReference(runId), resourceName, document.RootElement, cancellationToken);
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

                    logger.LogInformation("Imported LinkedIn page {PageNumber} with {ItemCount} item(s); next start {NextStart}.",
                        pageNumber, page.ItemCount, details.NextStart?.ToString() ?? "complete");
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
    private async Task<(Guid RunId, LinkedInImportDetails Details)> InitializeRunAsync(LinkedInImportResource resource, string runType,
        ImportMode mode, Guid? resumeRunId, DateTime? fromTimestampUtc, CancellationToken cancellationToken)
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

        // Fresh runs either derive an incremental inbox cursor or start from the first page.
        var newDetails = mode == ImportMode.Incremental
            ? await CreateIncrementalDetailsAsync(resource, runType, fromTimestampUtc, cancellationToken)
            : CreateFullDetails(resource);

        var createdRun = await rawRepository.CreateRunAsync(runType, Serialize(newDetails), cancellationToken);
        return (createdRun.Id, newDetails);
    }

    /// <summary>
    /// Builds the details record for an incremental LinkedIn run.
    /// </summary>
    private async Task<LinkedInImportDetails> CreateIncrementalDetailsAsync(LinkedInImportResource resource, string runType,
        DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        var details = CreateFullDetails(resource);

        if (resource != LinkedInImportResource.Inbox)
        {
            return details;
        }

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

        if (!baselineUtc.HasValue)
        {
            return details;
        }

        // LinkedIn inbox does not expose server-side time filtering, so incremental runs scan forward to the first page that is safely on or after the baseline.
        details.NextStart = await ResolveInboxStartOffsetAsync(resource, baselineUtc.Value, cancellationToken);
        details.LastCompletedPageNumber = 0;
        return details;
    }

    /// <summary>
    /// Resolves the first LinkedIn inbox page cursor that is safe for an incremental import baseline.
    /// </summary>
    private async Task<int> ResolveInboxStartOffsetAsync(LinkedInImportResource resource, DateTime baselineUtc, CancellationToken cancellationToken)
    {
        // Incremental inbox runs probe forward until the source window is safely on or after the requested baseline.
        int start = 0;

        while (true)
        {
            logger.LogDebug("Scanning LinkedIn inbox page start {Start} while resolving incremental baseline {BaselineUtc}.", start, baselineUtc);
            await foreach (var page in pageClient.GetPagesAsync(resource, resumeFrom: start, cancellationToken))
            {
                // Stop once LinkedIn reports no more data because there is nothing newer to skip over.
                if (page.ItemCount == 0 || page.IsDone)
                {
                    return start;
                }

                // Use the earliest message timestamp on the page so we only skip pages that are wholly older than the baseline.
                using var document = JsonDocument.Parse(page.Json);
                if (TryFindEarliestDate(document.RootElement, out var earliest) && earliest.HasValue && earliest.Value >= baselineUtc)
                {
                    return start;
                }

                // Bail out if the next cursor would not advance, which protects against malformed paging metadata.
                if (!page.NextStart.HasValue || page.NextStart.Value <= start)
                {
                    return start;
                }

                logger.LogDebug("Advancing LinkedIn inbox incremental scan from start {Start} to {NextStart}.", start, page.NextStart.Value);
                start = page.NextStart.Value;
            }
        }
    }

    /// <summary>
    /// Finds the earliest message timestamp present on one LinkedIn inbox page.
    /// </summary>
    private static bool TryFindEarliestDate(JsonElement root, out DateTime? earliestUtc)
    {
        earliestUtc = null;
        if (!root.TryGetProperty("elements", out var elements))
        {
            return false;
        }

        // LinkedIn inbox pages contain one or more snapshot groups, each with message dictionaries that include the DATE field.
        foreach (var element in elements.EnumerateArray())
        {
            if (!element.TryGetProperty("snapshotData", out var snapshotData))
            {
                continue;
            }

            foreach (var message in snapshotData.EnumerateArray())
            {
                // Normalize the provider date string before comparison because LinkedIn emits a non-ISO UTC suffix.
                string? raw = message.Str("DATE");
                string? parsed = ParseLinkedInMessageDate(raw);
                if (parsed is null)
                {
                    continue;
                }

                var value = DateTime.ParseAsUtc(parsed);
                earliestUtc = !earliestUtc.HasValue || value < earliestUtc.Value ? value : earliestUtc;
            }
        }

        return earliestUtc.HasValue;
    }

    /// <summary>
    /// Builds the details record for a full LinkedIn run.
    /// </summary>
    private LinkedInImportDetails CreateFullDetails(LinkedInImportResource resource)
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
        return DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal, out var value)
            ? value.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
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
