namespace Summerdawn.Evelyn.Database.Clean;

/// <summary>
/// Defines the operations required for the clean Evelyn SQLite database.
/// </summary>
public interface IEvelynCleanRepository
{
    /// <summary>
    /// Creates the schema for the clean database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task CreateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies pending migrations for the clean database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task MigrateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a SQL SELECT query (or CTE) and returns the results as a list of row dictionaries.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement or a CTE starting with <c>WITH</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql, CancellationToken cancellationToken = default);
}
