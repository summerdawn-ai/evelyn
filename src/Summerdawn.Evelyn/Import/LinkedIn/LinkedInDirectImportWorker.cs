using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Imports LinkedIn connector pages directly into raw tables while persisting run state in the raw database.
/// </summary>
public sealed class LinkedInDirectImportWorker(IEvelynRawRepository rawRepository, LinkedInDownloader downloader, IOptions<LinkedInConnectorOptions> options, ILogger<LinkedInDirectImportWorker> logger)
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
    public async Task<Guid> RunAsync(LinkedInDownloadResource resource, DirectImportMode mode, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting direct LinkedIn {Mode} import worker for {Resource}.", mode, resource);

        await using var connection = rawRepository.OpenConnection();
        await EnsureForeignKeysAsync(connection, cancellationToken);

        string runType = BuildRunType(resource);
        var (runId, payload) = await InitializeRunAsync(connection, resource, runType, mode, resumeRunId, fromTimestampUtc, cancellationToken);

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
                logger.LogError(ex, "Failed to download LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.", mode, resource, pageNumber, currentStart, runId);
                await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Faulted, Serialize(payload), DirectImportRunStore.SerializeError(ex), cancellationToken);
                logger.LogWarning("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}: state={State}, pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.", mode, resource, runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                return runId;
            }

            payload.LastCompletedPageNumber++;
            payload.NextStart = page.IsDone ? null : page.NextStart;
            payload.Status = page.IsDone ? "done" : "running";

            if (page.ItemCount > 0)
            {
                using var document = JsonDocument.Parse(page.Json);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                try
                {
                    await ImportOrchestrator.ImportLinkedInPageAsync(connection, payload.RunFolder, resource, document.RootElement, cancellationToken);
                    await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Running, Serialize(payload), null, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    logger.LogError(ex, "Failed to import LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} for run {RunId}.", mode, resource, pageNumber, currentStart, runId);
                    await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Faulted, Serialize(payload), DirectImportRunStore.SerializeError(ex), cancellationToken);
                    logger.LogWarning("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}: state={State}, pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.", mode, resource, runId, DirectImportRunState.Faulted, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
                    return runId;
                }
            }
            else
            {
                await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Running, Serialize(payload), null, cancellationToken);
            }

            logger.LogInformation("Imported LinkedIn {Mode} {Resource} page {PageNumber} starting at {Start} with {ItemCount} item(s); next start {NextStart}.", mode, resource, pageNumber, currentStart, page.ItemCount, payload.NextStart?.ToString() ?? "complete");
        }

        payload.Status = "done";
        payload.CompletedAtUtc = DateTime.UtcNow;
        payload.NextStart = null;
        await DirectImportRunStore.UpdateAsync(connection, runId, DirectImportRunState.Completed, Serialize(payload), null, cancellationToken);
        logger.LogInformation("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}: state={State}, pages={PageCount}, status={Status}, completedAtUtc={CompletedAtUtc}.", mode, resource, runId, DirectImportRunState.Completed, payload.LastCompletedPageNumber, payload.Status, payload.CompletedAtUtc);
        return runId;
    }

    private async Task<(Guid RunId, LinkedInRun Payload)> InitializeRunAsync(
        SqliteConnection connection,
        LinkedInDownloadResource resource,
        string runType,
        DirectImportMode mode,
        Guid? resumeRunId,
        DateTime? fromTimestampUtc,
        CancellationToken cancellationToken)
    {
        if (mode == DirectImportMode.Resume)
        {
            var existingRun = resumeRunId.HasValue
                ? await DirectImportRunStore.LoadAsync(connection, resumeRunId.Value, cancellationToken)
                : await DirectImportRunStore.LoadLatestAsync(connection, runType, [DirectImportRunState.Running, DirectImportRunState.Faulted], cancellationToken);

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
            : CreateFullPayload(resource);

        var createdRun = await DirectImportRunStore.CreateAsync(connection, runType, Serialize(newPayload), cancellationToken);
        return (createdRun.Id, newPayload);
    }

    private async Task<LinkedInRun> CreateIncrementalPayloadAsync(
        SqliteConnection connection,
        LinkedInDownloadResource resource,
        string runType,
        DateTime? fromTimestampUtc,
        CancellationToken cancellationToken)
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
            var completedRun = await DirectImportRunStore.LoadLatestAsync(connection, runType, [DirectImportRunState.Completed], cancellationToken);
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
                string? parsed = ImportOrchestrator.ParseLinkedInMessageDate(raw);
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

    private static async Task EnsureForeignKeysAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string BuildRunType(LinkedInDownloadResource resource) => $"LinkedIn/{resource.ToString().ToLowerInvariant()}";

    private sealed record LinkedInResourceDefinition(string ManifestName, string Domain);
}
