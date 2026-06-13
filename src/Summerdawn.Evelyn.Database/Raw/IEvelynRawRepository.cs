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
    /// <param name="cancellationToken">Cancels schema creation.</param>
    public Task CreateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies pending migrations for the raw database.
    /// </summary>
    /// <param name="cancellationToken">Cancels migration execution.</param>
    public Task MigrateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw data needed to build the derived projection.
    /// </summary>
    /// <param name="cancellationToken">Cancels snapshot loading.</param>
    /// <returns>The raw snapshot used by the conversion and enrichment builders.</returns>
    public Task<EnrichmentSnapshot> LoadRawEnrichmentSnapshotAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw email messages for one conversation window.
    /// </summary>
    public Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw LinkedIn messages for one conversation window.
    /// </summary>
    public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw calendar event for the specified identifier.
    /// </summary>
    public Task<CalendarEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw Outlook contact for the specified identifier.
    /// </summary>
    public Task<ContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw LinkedIn connection row for the specified profile URL.
    /// </summary>
    public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default);
}
