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
    /// Creates one persisted run row in the raw database.
    /// </summary>
    public Task<RunRecord> CreateRunAsync(string type, string detailsJson, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads one persisted run row by identifier.
    /// </summary>
    public Task<RunRecord?> LoadRunAsync(Guid runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the latest persisted run row for the given type and states.
    /// </summary>
    public Task<RunRecord?> LoadLatestRunAsync(string type, IReadOnlyList<string> states, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates one persisted run row.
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
