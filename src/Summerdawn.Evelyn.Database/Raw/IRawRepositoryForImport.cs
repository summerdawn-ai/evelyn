using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Defines the operations required for direct-import writes into the raw Evelyn SQLite database.
/// </summary>
public interface IRawRepositoryForImport
{
    /// <summary>
    /// Opens and returns a new connection to the database.
    /// </summary>
    public SqliteConnection OpenConnection();

    /// <summary>
    /// Creates one persisted run row in the raw database.
    /// </summary>
    public Task<RunRecord> CreateRunAsync(SqliteConnection connection, string type, string detailsJson, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads one persisted run row by identifier.
    /// </summary>
    public Task<RunRecord?> LoadRunAsync(SqliteConnection connection, Guid runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the latest persisted run row for the given type and states.
    /// </summary>
    public Task<RunRecord?> LoadLatestRunAsync(SqliteConnection connection, string type, IReadOnlyList<string> states, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates one persisted run row.
    /// </summary>
    public Task UpdateRunAsync(SqliteConnection connection, Guid runId, string state, string detailsJson, string? lastErrorResponseJson,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one Microsoft page payload into the raw tables.
    /// </summary>
    public Task<int> ImportMicrosoftPageAsync(SqliteConnection connection, string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one LinkedIn page payload into the raw tables.
    /// </summary>
    public Task<int> ImportLinkedInPageAsync(SqliteConnection connection, string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default);
}
