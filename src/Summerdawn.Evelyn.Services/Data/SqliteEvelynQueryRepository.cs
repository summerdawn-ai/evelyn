using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Services.Configuration;

namespace Summerdawn.Evelyn.Services.Data;

/// <summary>
/// Executes read-only queries against the Evelyn enriched SQLite database.
/// </summary>
public class SqliteEvelynQueryRepository(IOptions<EvelynOptions> options, ILogger<SqliteEvelynQueryRepository> logger)
    : IEvelynQueryRepository
{
    private readonly string connectionString = BuildConnectionString(options.Value.DatabasePath);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql, CancellationToken cancellationToken = default)
    {
        EnforceSelectOnly(sql);

        logger.LogDebug("Executing query: {Sql}", sql);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<IReadOnlyDictionary<string, object?>>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(row);
        }

        logger.LogDebug("Query returned {RowCount} row(s)", rows.Count);
        return rows;
    }

    private static string BuildConnectionString(string databasePath)
    {
        // WAL mode is enabled per-connection; foreign keys needed for joins to work correctly.
        return $"Data Source={databasePath};Foreign Keys=True;";
    }

    private static void EnforceSelectOnly(string sql)
    {
        // Strip leading whitespace and comments to find the first keyword.
        var trimmed = sql.AsSpan().TrimStart();

        // Skip line comments (-- ...) and block comments (/* ... */)
        while (trimmed.StartsWith("--", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal))
        {
            if (trimmed.StartsWith("--", StringComparison.Ordinal))
            {
                int nl = trimmed.IndexOf('\n');
                trimmed = nl < 0 ? [] : trimmed[(nl + 1)..].TrimStart();
            }
            else
            {
                int end = trimmed.IndexOf("*/", StringComparison.Ordinal);
                trimmed = end < 0 ? [] : trimmed[(end + 2)..].TrimStart();
            }
        }

        if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Only SELECT statements (and CTEs starting with WITH) are permitted.");
        }
    }
}
