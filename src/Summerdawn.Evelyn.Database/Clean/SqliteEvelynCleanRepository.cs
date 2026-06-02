using Microsoft.Extensions.Logging;

namespace Summerdawn.Evelyn.Database.Clean;

/// <summary>
/// Executes read-only queries against the clean Evelyn SQLite database.
/// </summary>
public sealed partial class SqliteEvelynCleanRepository(string databasePath, ILogger<SqliteEvelynCleanRepository> logger)
    : SqliteManifestRepository(databasePath), IEvelynCleanRepository
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Executing query: {Sql}", sql);
        var rows = await ExecuteReadOnlyQueryAsync(sql, cancellationToken);

        logger.LogDebug("Query returned {RowCount} row(s)", rows.Count);
        return rows;
    }
}
