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

    /// <summary>
    /// Loads the raw data needed to rebuild the deterministic clean enrichment projection.
    /// </summary>
    /// <param name="rawDatabasePath">The path to the raw Evelyn database.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The raw snapshot used by the deterministic enrichment builder.</returns>
    public Task<RawEnrichmentSnapshot> LoadRawEnrichmentSnapshotAsync(
        string rawDatabasePath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the deterministic clean enrichment projection with the supplied result.
    /// </summary>
    /// <param name="result">The deterministic enrichment result to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task ReplaceDeterministicBuildAsync(
        DeterministicBuildResult result,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the clean interactions that still need LLM-based summary enrichment.
    /// </summary>
    /// <param name="interactionTypes">The interaction types to consider.</param>
    /// <param name="limit">The maximum number of interactions to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The interactions that should be enriched.</returns>
    public Task<IReadOnlyList<InteractionEnrichmentCandidate>> LoadInteractionEnrichmentCandidatesAsync(
        IReadOnlyCollection<string> interactionTypes,
        int? limit = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw source material for a clean interaction enrichment task.
    /// </summary>
    /// <param name="rawDatabasePath">The path to the raw Evelyn database.</param>
    /// <param name="interactionType">The clean interaction type.</param>
    /// <param name="sourceEntityId">The raw source entity identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The raw source material used to enrich the interaction.</returns>
    public Task<InteractionEnrichmentSource> LoadInteractionEnrichmentSourceAsync(
        string rawDatabasePath,
        string interactionType,
        string sourceEntityId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists the LLM-based enrichment result for an interaction.
    /// </summary>
    /// <param name="result">The interaction enrichment result to persist.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task SaveInteractionEnrichmentAsync(
        InteractionEnrichmentResult result,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads LinkedIn profile URLs that are still pending public-profile enrichment.
    /// </summary>
    /// <param name="force">Whether to include previously successful fetches.</param>
    /// <param name="limit">The maximum number of URLs to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The LinkedIn profile URLs that should be fetched.</returns>
    public Task<IReadOnlyList<string>> LoadPendingLinkedInProfileUrlsAsync(
        bool force = false,
        int? limit = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts a fetched public LinkedIn profile payload.
    /// </summary>
    /// <param name="profile">The fetched profile payload.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task UpsertLinkedInProfileAsync(
        LinkedInProfileRecord profile,
        CancellationToken cancellationToken = default);
}
