namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Defines the foundational operations for the derived Evelyn SQLite database.
/// </summary>
public interface IEvelynDerivedRepository
{
    /// <summary>
    /// Creates the schema for the derived database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task CreateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies pending migrations for the derived database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task MigrateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a SQL SELECT query (or CTE) against the derived database.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement or a CTE starting with <c>WITH</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all contacts from the derived database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded contact rows.</returns>
    public Task<IReadOnlyList<ContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all contact identities from the derived database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded contact identity rows.</returns>
    public Task<IReadOnlyList<ContactIdentityRecord>> LoadContactIdentitiesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new contact and its initial identities in a single transaction.
    /// </summary>
    /// <param name="contact">The contact row to persist.</param>
    /// <param name="identities">The initial identity rows to persist for the contact.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task AddContactGraphAsync(
        ContactRecord contact,
        IReadOnlyCollection<ContactIdentityRecord> identities,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds multiple contacts and their identities in a single transaction.
    /// </summary>
    /// <param name="contacts">The contacts to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task AddContactGraphsAsync(
        IReadOnlyCollection<ContactRecordWithIdentities> contacts,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new contact identity to an existing contact.
    /// </summary>
    /// <param name="identity">The identity row to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task AddContactIdentityAsync(
        ContactIdentityRecord identity,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds multiple interactions and their participations in a single transaction.
    /// </summary>
    /// <param name="interactions">The interactions to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task AddInteractionsAsync(
        IReadOnlyCollection<InteractionRecordWithParticipations> interactions,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all derived stage-two data from the database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task ResetAsync(CancellationToken cancellationToken = default);
}
