using Microsoft.Extensions.Logging;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Provides schema creation and ad-hoc query support for the derived Evelyn SQLite database.
/// Specific pipeline read/write methods will be added as the new actors are implemented.
/// </summary>
public sealed class SqliteEvelynDerivedRepository(string databasePath, ILogger<SqliteEvelynDerivedRepository> logger)
    : SqliteManifestRepository(databasePath), IEvelynDerivedRepository
{
    /// <summary>
    /// Executes a read-only query against the derived database.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement or a CTE starting with <c>WITH</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Executing derived query: {Sql}", sql);
        var rows = await ExecuteReadOnlyQueryAsync(sql, cancellationToken);

        logger.LogDebug("Derived query returned {RowCount} row(s)", rows.Count);
        return rows;
    }
}
