using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Defines the operations required for the raw Evelyn SQLite database.
/// </summary>
public interface IEvelynRawRepository
{
    /// <summary>
    /// Opens and returns a new connection to the database.
    /// </summary>
    /// <returns>An open SQLite connection.</returns>
    public SqliteConnection OpenConnection();

    /// <summary>
    /// Creates the schema for the raw database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task CreateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies pending migrations for the raw database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task MigrateAsync(CancellationToken cancellationToken = default);
}
