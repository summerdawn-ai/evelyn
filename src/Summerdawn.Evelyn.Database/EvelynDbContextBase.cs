using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Provides manifest-driven schema, migration, and read-only query helpers for Evelyn SQLite EF Core contexts.
/// </summary>
public abstract class EvelynDbContextBase(DbContextOptions options) : DbContext(options)
{
    /// <summary>
    /// Gets the embedded-resource namespace used to resolve manifests and SQL files.
    /// </summary>
    protected abstract string ResourceNamespace { get; }

    private string DatabasePath =>
        Database.GetDbConnection() is SqliteConnection sqliteConnection
            && !string.IsNullOrWhiteSpace(sqliteConnection.DataSource)
            ? sqliteConnection.DataSource
            : throw new InvalidOperationException("The configured SQLite data source could not be determined.");

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    public Task CreateAsync(CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.CreateAsync(Database, DatabasePath, ResourceNamespace, cancellationToken);

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.MigrateAsync(Database, DatabasePath, ResourceNamespace, cancellationToken);

    /// <summary>
    /// Executes a read-only SQL query against the database.
    /// </summary>
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(
        string sql, CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.ExecuteReadOnlyQueryAsync(Database, DatabasePath, sql, cancellationToken);
}
