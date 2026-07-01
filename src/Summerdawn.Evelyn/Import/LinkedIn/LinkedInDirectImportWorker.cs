using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Imports LinkedIn connector pages directly into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class LinkedInDirectImportWorker(IRawRepositoryForImport rawRepository, LinkedInDownloader downloader,
    IOptions<LinkedInConnectorOptions> options, ILogger<LinkedInDirectImportWorker> logger)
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
    public async Task<Guid> RunAsync(LinkedInDownloadResource resource, DirectImportMode mode, Guid? resumeRunId = null,
        DateTime? fromTimestampUtc = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting direct LinkedIn {Mode} import worker for {Resource}.", mode, resource);

        // Keep the raw write boundary inside this worker so every resumable run owns one connection and one checkpoint stream.
        await using var connection = rawRepository.OpenConnection();

        string runType = BuildRunType(resource);
        var (runId, payload) = await InitializeRunAsync(connection, resource, runType, mode, resumeRunId, fromTimestampUtc, cancellationToken);

        // Resume work page-by-page so the persisted run state can be advanced after every successful page import.
        while (payload.NextStart.HasValue)
        {
            int currentStart = payload.NextStart.Value;
            int pageNumber = payload.LastCompletedPageNumber + 1;
            logger.LogDebug("Downloading LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start}.", mode, resource, pageNumber, currentStart);

            (string Json, bool IsDone, int ItemCount, int? NextStart) page;
            try
            {
                page = await downloader.DownloadPageAsync(payload.Domain, currentStart, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Failed to download LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                    mode, resource, pageNumber, currentStart, runId);
                await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Faulted.ToString(), Serialize(payload),
                    SerializeRunError(ex), cancellationToken);
                logger.LogWarning("LinkedIn import run {RunId} ended in {State}: pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.",
                    runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                return runId;
            }

            if (page.ItemCount > 0)
            {
                // Non-empty pages must commit their raw rows and run checkpoint together so a rerun never replays half of a page.
                using var document = JsonDocument.Parse(page.Json);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                var checkpointPayload = payload with
                {
                    LastCompletedPageNumber = payload.LastCompletedPageNumber + 1,
                    NextStart = page.IsDone ? null : page.NextStart,
                    Status = page.IsDone ? "done" : "running",
                };

                try
                {
                    await rawRepository.ImportLinkedInPageAsync(connection, payload.RunFolder, payload.Resource, document.RootElement, cancellationToken);
                    await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Running.ToString(),
                        Serialize(checkpointPayload), null, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    payload = checkpointPayload;
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    logger.LogError(ex,
                        "Failed to import LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.",
                        mode, resource, pageNumber, currentStart, runId);
                    await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Faulted.ToString(), Serialize(payload),
                        SerializeRunError(ex), cancellationToken);
                    logger.LogWarning("LinkedIn import run {RunId} ended in {State}: pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.",
                        runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                    return runId;
                }
            }
            else
            {
                var checkpointPayload = payload with
                {
                    LastCompletedPageNumber = payload.LastCompletedPageNumber + 1,
                    NextStart = page.IsDone ? null : page.NextStart,
                    Status = page.IsDone ? "done" : "running",
                };

                await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Running.ToString(),
                    Serialize(checkpointPayload), null, cancellationToken);
                payload = checkpointPayload;
            }

            logger.LogInformation("Imported LinkedIn page {PageNumber} with {ItemCount} item(s); next start {NextStart}.",
                pageNumber, page.ItemCount, payload.NextStart?.ToString() ?? "complete");
        }

        payload.Status = "done";
        payload.CompletedAtUtc = DateTime.UtcNow;
        payload.NextStart = null;
        await rawRepository.UpdateRunAsync(connection, runId, DirectImportRunState.Completed.ToString(), Serialize(payload), null, cancellationToken);
        logger.LogInformation("Completed LinkedIn import run {RunId}: state={State}, pages={PageCount}, completedAtUtc={CompletedAtUtc}.",
            runId, DirectImportRunState.Completed, payload.LastCompletedPageNumber, payload.CompletedAtUtc);
        return runId;
    }

    private async Task<(Guid RunId, LinkedInRun Payload)> InitializeRunAsync(SqliteConnection connection, LinkedInDownloadResource resource, string runType,
        DirectImportMode mode, Guid? resumeRunId, DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        if (mode == DirectImportMode.Resume)
        {
            // Resume mode restores the stored payload first so the worker continues exactly where the last checkpoint stopped.
            var existingRun = resumeRunId.HasValue
                ? await rawRepository.LoadRunAsync(connection, resumeRunId.Value, cancellationToken)
                : await rawRepository.LoadLatestRunAsync(connection, runType,
                    [DirectImportRunState.Running.ToString(), DirectImportRunState.Faulted.ToString()], cancellationToken);

            if (existingRun is null)
            {
                throw new InvalidOperationException($"No resumable run was found for type '{runType}'.");
            }

            var payload = Deserialize(existingRun.PayloadJson);
            await rawRepository.UpdateRunAsync(connection, existingRun.Id, DirectImportRunState.Running.ToString(), Serialize(payload), null, cancellationToken);
            return (existingRun.Id, payload);
        }

        var newPayload = mode == DirectImportMode.Incremental
            ? await CreateIncrementalPayloadAsync(connection, resource, runType, fromTimestampUtc, cancellationToken)
            : CreateFullPayload(resource);

        var createdRun = await rawRepository.CreateRunAsync(connection, runType, Serialize(newPayload), cancellationToken);
        return (createdRun.Id, newPayload);
    }

    private async Task<LinkedInRun> CreateIncrementalPayloadAsync(SqliteConnection connection, LinkedInDownloadResource resource, string runType,
        DateTime? fromTimestampUtc, CancellationToken cancellationToken)
    {
        var payload = CreateFullPayload(resource);

        if (resource != LinkedInDownloadResource.Inbox)
        {
            return payload;
        }

        DateTime? baselineUtc = fromTimestampUtc.HasValue
            ? DateTime.NormalizeToUtc(fromTimestampUtc.Value)
            : null;

        if (!baselineUtc.HasValue)
        {
            var completedRun = await rawRepository.LoadLatestRunAsync(connection, runType, [DirectImportRunState.Completed.ToString()], cancellationToken);
            if (completedRun is not null)
            {
                baselineUtc = Deserialize(completedRun.PayloadJson).StartedAtUtc;
            }
        }

        if (!baselineUtc.HasValue)
        {
            return payload;
        }

        payload.NextStart = await ResolveInboxStartOffsetAsync(payload.Domain, baselineUtc.Value, cancellationToken);
        payload.LastCompletedPageNumber = 0;
        payload.CompletedAtUtc = null;
        payload.Status = "running";
        return payload;
    }

    private async Task<int> ResolveInboxStartOffsetAsync(string domain, DateTime baselineUtc, CancellationToken cancellationToken)
    {
        // Incremental inbox runs probe forward until the source window is safely on or after the requested baseline.
        int start = 0;

        while (true)
        {
            logger.LogDebug("Scanning LinkedIn inbox page start {Start} while resolving incremental baseline {BaselineUtc}.", start, baselineUtc);
            var page = await downloader.DownloadPageAsync(domain, start, cancellationToken);
            if (page.ItemCount == 0 || page.IsDone)
            {
                return start;
            }

            using var document = JsonDocument.Parse(page.Json);
            if (TryFindEarliestDate(document.RootElement, out var earliest) && earliest.HasValue && earliest.Value >= baselineUtc)
            {
                return start;
            }

            if (!page.NextStart.HasValue || page.NextStart.Value <= start)
            {
                return start;
            }

            // Only advance when LinkedIn gives us a strictly forward cursor; that keeps the scan monotonic and resumable.
            logger.LogDebug("Advancing LinkedIn inbox incremental scan from start {Start} to {NextStart}.", start, page.NextStart.Value);
            start = page.NextStart.Value;
        }
    }

    private static bool TryFindEarliestDate(JsonElement root, out DateTime? earliestUtc)
    {
        earliestUtc = null;
        if (!root.TryGetProperty("elements", out var elements))
        {
            return false;
        }

        foreach (var element in elements.EnumerateArray())
        {
            if (!element.TryGetProperty("snapshotData", out var snapshotData))
            {
                continue;
            }

            foreach (var message in snapshotData.EnumerateArray())
            {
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

    private LinkedInRun CreateFullPayload(LinkedInDownloadResource resource)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:UserId' configuration.");
        var definition = resource switch
        {
            LinkedInDownloadResource.Inbox => new LinkedInResourceDefinition("inbox", "INBOX"),
            _ => new LinkedInResourceDefinition("connections", "CONNECTIONS"),
        };

        return new LinkedInRun
        {
            Status = "running",
            Resource = definition.ManifestName,
            Domain = definition.Domain,
            UserId = userId,
            OutputRoot = "direct://raw",
            ResourceRoot = "direct://raw",
            RunFolder = $"run://{Guid.NewGuid():D}",
            NextStart = 0,
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTime.UtcNow,
            CompletedAtUtc = null,
        };
    }

    private static LinkedInRun Deserialize(string payloadJson) =>
        JsonSerializer.Deserialize<LinkedInRun>(payloadJson, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize LinkedIn run payload.");

    private static string Serialize(LinkedInRun payload) => JsonSerializer.Serialize(payload, JsonOptions);

    private static string SerializeRunError(Exception exception)
    {
        var payload = new
        {
            type = exception.GetType().FullName,
            message = exception.Message,
        };

        return JsonSerializer.Serialize(payload);
    }

    private static string? ParseLinkedInMessageDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string normalized = raw.Trim().Replace(" UTC", "Z").Replace(' ', 'T');
        return DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal, out var value)
            ? value.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
            : raw;
    }

    private static string BuildRunType(LinkedInDownloadResource resource) => $"LinkedIn/{resource.ToString().ToLowerInvariant()}";

    private sealed record LinkedInResourceDefinition(string ManifestName, string Domain);
}
