using System.Reflection;
using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Provides shared manifest-driven schema creation and migration support for SQLite repositories.
/// </summary>
public abstract class SqliteManifestRepository(string databasePath)
{
    private static readonly Assembly ThisAssembly = typeof(SqliteManifestRepository).Assembly;

    private readonly string connectionString = BuildConnectionString(databasePath);

    /// <summary>
    /// Gets the database path for this repository.
    /// </summary>
    protected string DatabasePath { get; } = databasePath;

    /// <summary>
    /// Gets the embedded-resource namespace used to resolve manifests and SQL files.
    /// </summary>
    protected virtual string ResourceNamespace => GetType().Namespace
        ?? throw new InvalidOperationException($"{GetType().FullName} does not have a namespace.");

    /// <summary>
    /// Opens and returns a new connection to the database.
    /// </summary>
    public SqliteConnection OpenConnection()
    {
        EnsureDatabaseDirectoryExists();

        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public async Task CreateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();

        foreach (string relativePath in LoadManifest("schema.json"))
        {
            await ExecuteSqlAsync(connection, LoadSqlFile(relativePath), cancellationToken);
        }
    }

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();

        foreach (string relativePath in LoadManifest("migrations.json"))
        {
            string sql = LoadSqlFile(relativePath);

            try
            {
                await ExecuteSqlAsync(connection, sql, cancellationToken);
            }
            catch (SqliteException ex) when (ShouldIgnoreMigrationException(ex))
            {
                // The migration was already applied in an existing database; keep migration scripts idempotent.
            }
        }
    }

    /// <summary>
    /// Executes a read-only SQL query against the repository database.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement or a CTE starting with <c>WITH</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    protected async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(
        string sql,
        CancellationToken cancellationToken = default)
    {
        EnforceSelectOnly(sql);

        await using var connection = OpenConnection();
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

        return rows;
    }

    /// <summary>
    /// Determines whether a migration exception can be safely ignored.
    /// </summary>
    /// <param name="exception">The exception thrown while running a migration.</param>
    /// <returns><see langword="true"/> when the migration can be treated as already applied.</returns>
    protected virtual bool ShouldIgnoreMigrationException(SqliteException exception) =>
        exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Validates that the supplied SQL is read-only.
    /// </summary>
    /// <param name="sql">The SQL text to validate.</param>
    protected static void EnforceSelectOnly(string sql)
    {
        var trimmed = sql.AsSpan().TrimStart();

        while (trimmed.StartsWith("--", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal))
        {
            if (trimmed.StartsWith("--", StringComparison.Ordinal))
            {
                int newlineIndex = trimmed.IndexOf('\n');
                trimmed = newlineIndex < 0 ? [] : trimmed[(newlineIndex + 1)..].TrimStart();
            }
            else
            {
                int endCommentIndex = trimmed.IndexOf("*/", StringComparison.Ordinal);
                trimmed = endCommentIndex < 0 ? [] : trimmed[(endCommentIndex + 2)..].TrimStart();
            }
        }

        if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Only SELECT statements (and CTEs starting with WITH) are permitted.");
        }
    }

    private static async Task ExecuteSqlAsync(
        SqliteConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string BuildConnectionString(string databasePath) =>
        // Pooling=False prevents stale ATTACH aliases bleeding across pooled connections.
        // Connection pooling provides negligible benefit for an in-process SQLite file.
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    private void EnsureDatabaseDirectoryExists()
    {
        string? directoryPath = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }
    }

    private string[] LoadManifest(string manifestFileName)
    {
        string resourceName = $"{ResourceNamespace}.{manifestFileName}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");

        return JsonSerializer.Deserialize<string[]>(stream)
            ?? throw new InvalidOperationException($"{manifestFileName} is empty or invalid.");
    }

    private string LoadSqlFile(string relativePath)
    {
        string resourceName = $"{ResourceNamespace}.{relativePath.Replace('/', '.').Replace('\\', '.')}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded SQL resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
