namespace Summerdawn.Evelyn.Services.Data;

/// <summary>
/// Provides read-only query access to the Evelyn enriched database.
/// </summary>
public interface IEvelynQueryRepository
{
    /// <summary>
    /// Executes a SQL SELECT query and returns the results as a list of row dictionaries.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql, CancellationToken cancellationToken = default);
}
