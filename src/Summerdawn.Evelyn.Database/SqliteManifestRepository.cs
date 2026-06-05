using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Provides shared manifest-driven schema creation and migration support for SQLite repositories.
/// </summary>
public abstract class SqliteManifestRepository(string databasePath)
{
    private readonly string connectionString = ManifestSqlRunner.BuildConnectionString(databasePath);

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
        ManifestSqlRunner.EnsureDatabaseDirectoryExists(DatabasePath);

        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task CreateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await ManifestSqlRunner.CreateAsync(connection, ResourceNamespace, cancellationToken);
    }

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await ManifestSqlRunner.MigrateAsync(connection, ResourceNamespace, cancellationToken);
    }

    /// <summary>
    /// Executes a read-only SQL query against the repository database.
    /// </summary>
    /// <param name="sql">
    /// A SQLite SELECT statement or a CTE starting with <c>WITH</c>.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    protected async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(
        string sql, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ManifestSqlRunner.ExecuteReadOnlyQueryAsync(connection, sql, cancellationToken);
    }

    /// <summary>
    /// Determines whether a migration exception can be safely ignored.
    /// </summary>
    /// <param name="exception">
    /// The exception thrown while running a migration.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the migration can be treated as already applied.
    /// </returns>
    protected virtual bool ShouldIgnoreMigrationException(SqliteException exception) =>
        ManifestSqlRunner.ShouldIgnoreMigrationException(exception);

    /// <summary>
    /// Validates that the supplied SQL is read-only.
    /// </summary>
    /// <param name="sql">
    /// The SQL text to validate.
    /// </param>
    protected static void EnforceSelectOnly(string sql)
        => ManifestSqlRunner.EnforceSelectOnly(sql);
}
