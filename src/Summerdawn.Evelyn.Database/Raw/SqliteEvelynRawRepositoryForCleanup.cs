using System.Globalization;
using System.Runtime.CompilerServices;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Reads lightweight cleanup candidates and applies guarded deletes and run history writes to the raw SQLite database.
/// </summary>
/// <remarks>
/// Selection uses a read cursor outside the write transaction. The caller finishes enumeration before taking
/// the write lock, so a concurrent import can replace a candidate before deletion. Each delete therefore checks
/// both the primary key and the original import reference, even during forced cleanup.
/// </remarks>
public sealed class SqliteEvelynRawRepositoryForCleanup(string databasePath) : SqliteRepository(databasePath), IEvelynRawRepositoryForCleanup
{
    /// <inheritdoc />
    public async IAsyncEnumerable<CleanupCandidateProjection> LoadCleanupCandidatesAsync(string resource, bool includeMetadata,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        string key = GetPrimaryKey(resource);
        string messageColumns = resource switch
        {
            "MicrosoftEmail" => ", p.ConversationId, p.ReceivedAtUtc, p.SentAtUtc, p.CreatedAtUtc",
            "LinkedInMessage" => ", p.ConversationId, p.SentAtUtc",
            _ => string.Empty,
        };

        // Resolve RunId=<guid> against the indexed import ID. The left join keeps uncovered rows in the source count.
        // Forced cleanup only needs the two values used by the guarded delete.
        string sql = includeMetadata
            ? $"""
                SELECT p.{key}, p.RunReference, r.UpdatedAtUtc{messageColumns}
                FROM {resource} p
                LEFT JOIN Run r ON r.Id = substr(p.RunReference, 7) AND substr(p.RunReference, 1, 6) = 'RunId='
                    AND r.Operation = 'Import' AND r.Type = '{resource}' AND r.State IN ('Completed', 'Interrupted', 'Faulted')
                """
            : $"SELECT {key}, RunReference FROM {resource}";
        await using var command = CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            DateTime? ended = null;
            string? conversationId = null;
            DateTime? timestamp = null;
            if (includeMetadata)
            {
                // Parse full-precision UTC instants: rounding an import finish can change which conversion covers it.
                if (!reader.IsDBNull(2) && DateTime.TryParse(reader.GetString(2), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant))
                {
                    ended = instant;
                }

                if (resource is "MicrosoftEmail" or "LinkedInMessage")
                {
                    conversationId = reader.IsDBNull(3) ? null : reader.GetString(3);
                    timestamp = SqliteEvelynRawRepository.GetUtcTimestampOrNull(reader, 4);
                    if (resource == "MicrosoftEmail")
                    {
                        // Match conversion's receive-time fallback without materializing an email or its participants.
                        timestamp = MicrosoftEmailRecord.GetCanonicalTimestampUtc(timestamp, SqliteEvelynRawRepository.GetUtcTimestampOrNull(reader, 5),
                            SqliteEvelynRawRepository.GetUtcTimestampOrNull(reader, 6));
                    }
                }
            }

            yield return new CleanupCandidateProjection(resource, reader.GetValue(0), reader.GetString(1), ended, conversationId, timestamp);
        }
    }

    /// <inheritdoc />
    public async Task<int> DeleteAsync(string resource, IReadOnlyList<(object Id, string RunReference)> candidates, CancellationToken cancellationToken = default)
    {
        string key = GetPrimaryKey(resource);
        if (candidates.Count == 0)
        {
            return 0;
        }

        // Enable overwriting of deleted content on the same connection that performs the deletes.
        await using var command = CreateCommand("PRAGMA secure_delete = ON");
        await command.ExecuteNonQueryAsync(cancellationToken);

        // Reuse one statement for the batch. Only LinkedIn messages have integer primary keys.
        command.CommandText = $"DELETE FROM {resource} WHERE {key} = $id AND RunReference = $reference";
        var id = command.Parameters.Add("$id", resource == "LinkedInMessage" ? SqliteType.Integer : SqliteType.Text);
        var reference = command.Parameters.Add("$reference", SqliteType.Text);
        command.Prepare();

        int deleted = 0;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            id.Value = candidate.Id;
            reference.Value = candidate.RunReference;
            deleted += await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return deleted;
    }

    /// <inheritdoc />
    public async Task CreateRunAsync(RunRecord run, CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand("""
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ($id, $operation, $type, $state, $details, $error, $start, $end)
            """, ("$id", run.Id.ToString("D")), ("$operation", run.Operation), ("$type", run.Type), ("$state", run.State),
            ("$details", run.DetailsJson), ("$error", run.LastErrorResponseJson), ("$start", run.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture)),
            ("$end", run.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture)));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> CompactAsync(CancellationToken cancellationToken = default)
    {
        // Avoid rewriting the file unless at least 64 MiB and a quarter of its pages can be reclaimed.
        await using var command = CreateCommand("""
            SELECT freelist_count * page_size >= 67108864 AND freelist_count * 4 >= page_count
            FROM pragma_freelist_count, pragma_page_size, pragma_page_count
            """);
        if (await command.ExecuteScalarAsync(cancellationToken) is not 1L)
        {
            return false;
        }

        command.CommandText = "VACUUM";
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> TruncateWalAsync(CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand("PRAGMA wal_checkpoint(TRUNCATE)");
        // The first checkpoint result column is nonzero if a reader or writer prevented truncation.
        return await command.ExecuteScalarAsync(cancellationToken) is 0L;
    }

    // Allow only known table and key identifiers before composing SQL.
    private static string GetPrimaryKey(string resource) => resource switch
    {
        "MicrosoftEmail" => "MessageId",
        "MicrosoftEvent" => "EventId",
        "MicrosoftContact" => "ContactId",
        "LinkedInMessage" => "Id",
        "LinkedInConnection" => "ProfileUrl",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };
}
