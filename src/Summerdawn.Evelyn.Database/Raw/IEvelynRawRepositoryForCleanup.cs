namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Provides raw record metadata, guarded deletion, run history writes and database maintenance for cleanup.
/// </summary>
/// <remarks>
/// The caller selects eligible records before opening a transaction, then commits the deletions and the completed
/// run together. Failed or canceled runs are recorded separately after rollback. Maintenance runs outside a transaction.
/// </remarks>
public interface IEvelynRawRepositoryForCleanup
{
    /// <summary>
    /// Begins the write transaction for one resource's deletions and successful run history entry.
    /// </summary>
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the active cleanup transaction and releases its connection.
    /// </summary>
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards all changes in the active cleanup transaction and releases its connection.
    /// </summary>
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts raw records without loading candidates when no conversion covers the resource.
    /// </summary>
    /// <param name="tableName">The raw source table to count.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>The number of records currently in the table.</returns>
    public Task<int> CountAsync(string tableName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one resource's keys and original import references without loading source payloads.
    /// </summary>
    /// <param name="resource">The raw source table to inspect.</param>
    /// <param name="includeMetadata">Whether to include import completion and message metadata for normal eligibility checks.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>One projection per raw record, including records with no matching completed import.</returns>
    public IAsyncEnumerable<CleanupCandidateProjection> LoadCleanupCandidatesAsync(string resource, bool includeMetadata, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes selected records only if they still belong to the imports observed during selection.
    /// </summary>
    /// <remarks>
    /// A replacement written by another import is retained. This operation does not create a run or commit;
    /// the caller must write the successful outcome in the same transaction before committing.
    /// </remarks>
    /// <param name="resource">The raw source table to delete from.</param>
    /// <param name="candidates">Primary keys and original import references selected for deletion from this resource.</param>
    /// <param name="cancellationToken">Cancels deletion between or during writes.</param>
    /// <returns>The number of records actually deleted, excluding replacements and already removed records.</returns>
    public Task<int> DeleteAsync(string resource, IReadOnlyList<(object Id, string RunReference)> candidates, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts a terminal cleanup outcome in the active transaction, or independently when none is active.
    /// </summary>
    /// <param name="run">The resource, state, timestamps, counts and optional error information for this run.</param>
    /// <param name="cancellationToken">Cancels the history write.</param>
    public Task CreateRunAsync(RunRecord run, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reclaims unused space when both the absolute and relative free space thresholds are met.
    /// </summary>
    /// <param name="cancellationToken">Cancels database compaction.</param>
    /// <returns>True if the database was compacted.</returns>
    public Task<bool> CompactAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to truncate the raw write-ahead log after the selected resources have committed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the checkpoint.</param>
    /// <returns>False if other connections prevented truncation; otherwise true.</returns>
    public Task<bool> TruncateWalAsync(CancellationToken cancellationToken = default);
}
