using System.Text.Json;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Defines the operations required for direct-import writes into the raw Evelyn SQLite database.
/// </summary>
public interface IEvelynRawRepositoryForImport
{
    /// <summary>
    /// Begins one repository-owned transaction for direct imports.
    /// </summary>
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the active repository-owned transaction.
    /// </summary>
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the active repository-owned transaction.
    /// </summary>
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts an import run for the specified source table.
    /// </summary>
    /// <remarks>
    /// Also marks any earlier running imports of the same type as interrupted.
    /// </remarks>
    public Task<RunRecord> CreateRunAsync(string type, string detailsJson, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an import with a checkpoint prepared from the last attempt and latest completed import in the same write transaction.
    /// </summary>
    public Task<(RunRecord Run, int InterruptedCount)> StartRunAsync(string type, Func<RunRecord?, RunRecord?, string> prepare,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads an import run by identifier.
    /// </summary>
    public Task<RunRecord?> LoadRunAsync(Guid runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the most recently updated import for the specified source table and states.
    /// </summary>
    public Task<RunRecord?> LoadLatestRunAsync(string type, IReadOnlyList<string> states, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a running import's state and checkpoint, rejecting changes to terminal runs.
    /// </summary>
    public Task UpdateRunAsync(Guid runId, string state, string detailsJson, string? lastErrorResponseJson,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one Microsoft page payload into the raw tables.
    /// </summary>
    public Task<int> ImportMicrosoftPageAsync(string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one LinkedIn page payload into the raw tables.
    /// </summary>
    public Task<int> ImportLinkedInPageAsync(string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default);
}
