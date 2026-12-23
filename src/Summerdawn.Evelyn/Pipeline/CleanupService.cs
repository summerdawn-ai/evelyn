using System.Diagnostics;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Cleanup;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Removes one resource's raw records once conversion has covered their import and refinement no longer needs them.
/// </summary>
/// <remarks>
/// Each resource has its own transaction and terminal run. The orchestrator selects resources independently of
/// active connectors and schedules database maintenance once after the selected cleanups succeed.
/// </remarks>
public sealed class CleanupService(IEvelynRawRepositoryForCleanup raw, EvelynDerivedDbContext derived, ILogger<CleanupService> logger)
{
    /// <summary>
    /// Cleans one Microsoft resource and records the outcome in the raw database.
    /// </summary>
    /// <param name="resource">The Microsoft resource to clean.</param>
    /// <param name="force">Discards even unconverted records and inputs for unfinished refinement when true.</param>
    /// <param name="cancellationToken">Cancels selection or the active write transaction.</param>
    /// <returns>The counts for the committed cleanup run.</returns>
    public Task<CleanupResult> CleanupMicrosoftAsync(MicrosoftResource resource, bool force = false, CancellationToken cancellationToken = default)
    {
        var kind = resource switch
        {
            MicrosoftResource.Contacts => DataSourceKind.MicrosoftContact,
            MicrosoftResource.Email => DataSourceKind.EmailConversation,
            MicrosoftResource.Calendar => DataSourceKind.CalendarEvent,
            _ => throw new ArgumentOutOfRangeException(nameof(resource)),
        };
        return CleanupAsync(RunHelper.GetSourceType(resource), kind, force, cancellationToken);
    }

    /// <summary>
    /// Cleans one LinkedIn resource and records the outcome in the raw database.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to clean.</param>
    /// <param name="force">Discards even unconverted records and inputs for unfinished refinement when true.</param>
    /// <param name="cancellationToken">Cancels selection or the active write transaction.</param>
    /// <returns>The counts for the committed cleanup run.</returns>
    public Task<CleanupResult> CleanupLinkedInAsync(LinkedInResource resource, bool force = false, CancellationToken cancellationToken = default)
    {
        var kind = resource switch
        {
            LinkedInResource.Connections => DataSourceKind.LinkedInConnection,
            LinkedInResource.Inbox => DataSourceKind.LinkedInConversation,
            _ => throw new ArgumentOutOfRangeException(nameof(resource)),
        };
        return CleanupAsync(RunHelper.GetSourceType(resource), kind, force, cancellationToken);
    }

    /// <summary>
    /// Reclaims unused space and attempts to truncate the write-ahead log after the last resource commits.
    /// </summary>
    /// <remarks>
    /// Maintenance is best effort. A busy database or failed vacuum cannot invalidate committed cleanup runs.
    /// </remarks>
    /// <param name="cancellationToken">Cancels maintenance.</param>
    public async Task MaintainDatabaseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (await raw.CompactAsync(cancellationToken))
            {
                logger.LogInformation("Compacted the raw database after cleanup.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The raw database could not be compacted after cleanup.");
        }

        try
        {
            if (!await raw.TruncateWalAsync(cancellationToken))
            {
                logger.LogWarning("The raw write-ahead log was busy and could not be truncated after cleanup.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The raw write-ahead log could not be truncated after cleanup.");
        }
    }

    /// <summary>
    /// Selects records before taking the write lock and commits their deletion together with the cleanup counts.
    /// </summary>
    /// <remarks>
    /// A failed or canceled attempt records a separate terminal outcome after rollback and stops the cycle.
    /// Retrying recomputes eligibility from current history and pending work; no cleanup cursor is needed.
    /// </remarks>
    private async Task<CleanupResult> CleanupAsync(string resource, DataSourceKind kind, bool force, CancellationToken cancellationToken)
    {
        var runId = Guid.NewGuid();
        var started = DateTime.UtcNow;
        logger.LogInformation("Starting cleanup of {Resource} for run {RunId}.", resource, runId);
        if (force)
        {
            logger.LogWarning("Forced cleanup of {Resource} will discard unconverted and pending payloads and may require a full reimport.", resource);
        }

        CleanupResult result;
        TimeSpan lockDuration;
        try
        {
            var (sourceCount, candidates) = await SelectDeletionCandidatesAsync(resource, kind, force, cancellationToken);
            (result, lockDuration) = await DeleteAndRecordAsync(resource, runId, started, force, sourceCount, candidates, cancellationToken);
        }
        catch (Exception ex)
        {
            await RecordFailureAsync(resource, runId, started, force, ex);
            throw;
        }

        logger.LogInformation(
            "Completed cleanup of {Resource} for run {RunId} with {SourceCount} source records, {DeletedCount} deleted and {RetainedCount} retained, " +
            "and held the write lock for {Duration}.", resource, runId, result.SourceCount, result.DeletedCount, result.RetainedCount, lockDuration);
        return result;
    }

    /// <summary>
    /// Commits the actual deletion count and the completed run in the same transaction so neither can survive alone.
    /// </summary>
    private async Task<(CleanupResult Result, TimeSpan LockDuration)> DeleteAndRecordAsync(string resource, Guid runId, DateTime started, bool force,
        int sourceCount, IReadOnlyList<(object Id, string RunReference)> candidates, CancellationToken cancellationToken)
    {
        CleanupResult result;

        // Even a pass with no deletions must commit a successful history entry.
        await raw.BeginTransactionAsync(cancellationToken);
        long acquired = Stopwatch.GetTimestamp();
        try
        {
            int deleted = await raw.DeleteAsync(resource, candidates, cancellationToken);
            result = new CleanupResult(sourceCount, deleted);
            string details = JsonSerializer.Serialize(new { source = result.SourceCount, deleted = result.DeletedCount, retained = result.RetainedCount, force });
            await raw.CreateRunAsync(new RunRecord(runId, "Cleanup", resource, "Completed", details, null, started, DateTime.UtcNow), cancellationToken);
        }
        catch
        {
            await raw.RollbackTransactionAsync(CancellationToken.None);
            throw;
        }

        // Commit releases the transaction even on failure, so do not attempt a second rollback.
        await raw.CommitTransactionAsync(cancellationToken);
        return (result, Stopwatch.GetElapsedTime(acquired));
    }

    /// <summary>
    /// Records an unsuccessful attempt independently of the rolled-back transaction and caller cancellation.
    /// </summary>
    private async Task RecordFailureAsync(string resource, Guid runId, DateTime started, bool force, Exception ex)
    {
        string state = ex is OperationCanceledException ? "Canceled" : "Faulted";
        if (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Cleanup of {Resource} failed for run {RunId}.", resource, runId);
        }

        // Preserve the original failure and keep potentially sensitive exception messages out of history.
        try
        {
            string details = JsonSerializer.Serialize(new { deleted = 0, force });
            string error = JsonSerializer.Serialize(new { type = ex.GetType().Name });
            await raw.CreateRunAsync(new RunRecord(runId, "Cleanup", resource, state, details, error, started, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception historyError)
        {
            logger.LogError(historyError, "Could not record the outcome of cleanup run {RunId}.", runId);
        }
    }

    /// <summary>
    /// Collects only the keys and original import references needed for guarded deletion.
    /// </summary>
    private async Task<(int SourceCount, List<(object Id, string RunReference)> Candidates)> SelectDeletionCandidatesAsync(string resource,
        DataSourceKind kind, bool force, CancellationToken cancellationToken)
    {
        // Fix the coverage boundary before reading pending work. Forced cleanup needs neither derived query.
        var conversionStart = force ? null : await GetLatestConversionStartAsync(resource, cancellationToken);
        if (!force && conversionStart is null)
        {
            return (await raw.CountAsync(resource, cancellationToken), []);
        }

        var pending = new CleanupPendingSources(kind);
        if (!force)
        {
            if (kind is DataSourceKind.MicrosoftContact or DataSourceKind.LinkedInConnection)
            {
                await LoadPendingContactsAsync(pending, kind, cancellationToken);
            }
            else
            {
                await LoadPendingInteractionsAsync(pending, kind, cancellationToken);
            }
        }

        int sourceCount = 0;
        List<(object Id, string RunReference)> candidates = [];
        await foreach (var candidate in raw.LoadCleanupCandidatesAsync(resource, includeMetadata: !force, cancellationToken))
        {
            sourceCount++;
            // A conversion that started during the writing import may not have seen this record.
            if (!force && (candidate.ImportCompletedAtUtc is not { } completed || completed >= conversionStart || pending.Contains(candidate)))
            {
                continue;
            }

            candidates.Add((candidate.Id, candidate.RunReference));
        }

        return (sourceCount, candidates);
    }

    /// <summary>
    /// Gets the latest start time of a successful conversion of this resource, or null if none is known.
    /// </summary>
    private async Task<DateTime?> GetLatestConversionStartAsync(string resource, CancellationToken cancellationToken)
    {
        var rows = await derived.ExecuteReadOnlyQueryAsync($"""
            SELECT MAX(CreatedAtUtc) AS Start FROM Run
            WHERE Operation = 'Convert' AND Type = '{resource}' AND State = 'Completed'
            """, cancellationToken);
        return (rows.Single()["Start"] as string).TryParseAsUtc();
    }

    /// <summary>
    /// Protects pending calendar events by ID and pending conversations by their inclusive source windows.
    /// </summary>
    private async Task LoadPendingInteractionsAsync(CleanupPendingSources pending, DataSourceKind kind, CancellationToken cancellationToken)
    {
        var rows = await derived.ExecuteReadOnlyQueryAsync($"""
            SELECT SourceReference FROM Interaction WHERE SourceKind = '{kind}' AND NeedsEnrichment = 1
            """, cancellationToken);
        foreach (var row in rows)
        {
            var source = SourceReferenceCodec.TryParse(kind, (string)row["SourceReference"]!)
                ?? throw new InvalidDataException($"Cannot determine the pending source material for {kind}.");
            if (kind == DataSourceKind.CalendarEvent)
            {
                pending.AddSource(source.Primary);
                continue;
            }

            // Missing bounds must not release messages that might belong to an unfinished conversation.
            var first = source.First.TryParseAsUtc() ?? DateTime.MinValue;
            var last = source.Last.TryParseAsUtc() ?? DateTime.MaxValue;
            if (last < first)
            {
                throw new InvalidDataException($"The pending {kind} window ends before it starts.");
            }

            pending.AddConversationWindow(source.Primary, first, last);
        }
    }

    /// <summary>
    /// Protects profiles needed to resolve unassigned identities or enrich contacts that may span several providers.
    /// </summary>
    /// <remarks>
    /// A contact's own source reference identifies only one profile. Identities can point to additional profiles
    /// through their provider keys or through the source references of secondary email and phone identities.
    /// </remarks>
    private async Task LoadPendingContactsAsync(CleanupPendingSources pending, DataSourceKind kind, CancellationToken cancellationToken)
    {
        var identity = kind == DataSourceKind.MicrosoftContact ? ContactIdentityType.MicrosoftContactId : ContactIdentityType.LinkedInProfileUrl;
        // Read both sides of an identity assignment in one snapshot. A pending contact may use identities from several sources.
        var rows = await derived.ExecuteReadOnlyQueryAsync($"""
            SELECT SourceReference, NULL AS SourceKey FROM Contact WHERE SourceKind = '{kind}' AND NeedsEnrichment = 1
            UNION ALL
            SELECT CASE WHEN i.SourceKind = '{kind}' THEN i.SourceReference END, CASE WHEN i.Type = '{identity}' THEN i.Value END
            FROM ContactIdentity i LEFT JOIN Contact c ON c.Id = i.ContactId
            WHERE (i.Type = '{identity}' OR i.SourceKind = '{kind}') AND (c.Id IS NULL OR c.NeedsEnrichment = 1)
            """, cancellationToken);
        foreach (var row in rows)
        {
            if (row["SourceKey"] is string key)
            {
                pending.AddSource(key);
            }

            if (row["SourceReference"] is string reference)
            {
                // Email and phone identities carry the owning Microsoft contact ID before their secondary key.
                string primary = kind == DataSourceKind.MicrosoftContact ? reference.Split(';', 2)[0] : reference;
                if (SourceReferenceCodec.TryParse(kind, primary) is { } source)
                {
                    pending.AddSource(source.Primary);
                }
            }
        }
    }
}
