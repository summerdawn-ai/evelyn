namespace Summerdawn.Evelyn.Database.Shared;

/// <summary>
/// Defines the foundational operations for the shared Evelyn SQLite database.
/// The shared database holds cross-pipeline caches, such as public LinkedIn profiles, that are
/// independent of any single pipeline run and may be reused across environments.
/// </summary>
public interface IEvelynSharedRepository
{
    /// <summary>
    /// Creates the schema for the shared database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task CreateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies pending migrations for the shared database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task MigrateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts a fetched public LinkedIn profile cache entry.
    /// A result whose <c>ProfileJson</c> is the JSON literal <c>null</c> is a tombstone — it indicates
    /// the profile was definitively not found and should not be re-fetched.
    /// </summary>
    /// <param name="profile">The fetched profile payload.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task UpsertLinkedInProfileAsync(
        LinkedInProfileRecord profile,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads one cached public LinkedIn profile entry by URL.
    /// </summary>
    /// <param name="linkedInProfileUrl">The public LinkedIn profile URL.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The cached payload row when present, or <see langword="null"/> on a cache miss.</returns>
    public Task<LinkedInProfileRecord?> LoadLinkedInProfileAsync(
        string linkedInProfileUrl,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the set of all LinkedIn profile URLs that have a cache entry (positive or tombstone).
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>All cached profile URLs.</returns>
    public Task<IReadOnlyList<string>> LoadCachedLinkedInProfileUrlsAsync(
        CancellationToken cancellationToken = default);
}
