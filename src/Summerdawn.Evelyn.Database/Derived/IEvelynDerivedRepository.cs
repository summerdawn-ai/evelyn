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
    /// Loads all contacts together with their identities for stage-three contact enrichment.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded contact aggregates.</returns>
    public Task<IReadOnlyList<ContactRecordWithIdentities>> LoadContactsForEnrichmentAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all LinkedIn profile URLs referenced by contact identities in the derived database.
    /// Used by the LinkedIn profile enrichment service to determine which profiles need caching.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The distinct LinkedIn profile URLs found in contact identities.</returns>
    public Task<IReadOnlyList<string>> LoadLinkedInContactProfileUrlsAsync(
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
    /// Loads interactions in the supplied processing state together with their already linked contacts.
    /// </summary>
    /// <param name="processingState">The processing state to load.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded interaction contexts.</returns>
    public Task<IReadOnlyList<EnrichInteractionContext>> LoadInteractionsForEnrichmentAsync(
        string processingState,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the filtering outcome for a persisted interaction.
    /// </summary>
    /// <param name="interactionId">The interaction identifier.</param>
    /// <param name="isConfidential">Whether the interaction is confidential.</param>
    /// <param name="isIrrelevant">Whether the interaction is irrelevant.</param>
    /// <param name="processingState">The new processing state.</param>
    /// <param name="timestampUtc">The timestamp for the update.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task UpdateInteractionFilterAsync(
        string interactionId,
        bool isConfidential,
        bool isIrrelevant,
        string processingState,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the summary and topic tags produced during interaction enrichment.
    /// </summary>
    /// <param name="interactionId">The interaction identifier.</param>
    /// <param name="summary">The optional summary.</param>
    /// <param name="topics">The topic tags to persist.</param>
    /// <param name="processingState">The new processing state.</param>
    /// <param name="timestampUtc">The timestamp for the update.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task SaveInteractionEnrichmentAsync(
        string interactionId,
        string? summary,
        IReadOnlyList<string> topics,
        string processingState,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the summary and topic tags produced during contact enrichment.
    /// </summary>
    /// <param name="contactId">The contact identifier.</param>
    /// <param name="summary">The optional summary.</param>
    /// <param name="topics">The topic tags to persist.</param>
    /// <param name="timestampUtc">The timestamp for the update.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task SaveContactEnrichmentAsync(
        string contactId,
        string? summary,
        IReadOnlyList<string> topics,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds additional participations to existing interactions.
    /// </summary>
    /// <param name="participations">The participation rows to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task AddParticipationsAsync(
        IReadOnlyCollection<ParticipationRecord> participations,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all derived stage-two data from the database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task ResetAsync(CancellationToken cancellationToken = default);
}
