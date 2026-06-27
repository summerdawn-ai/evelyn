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
    /// Loads all raw Microsoft contacts in conversion order.
    /// </summary>
    public Task<IReadOnlyList<MicrosoftContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all raw LinkedIn connections in conversion order.
    /// </summary>
    public Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all raw Microsoft email messages that belong to conversations.
    /// </summary>
    public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all raw LinkedIn messages in conversion order.
    /// </summary>
    public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all raw Microsoft calendar events in conversion order.
    /// </summary>
    public Task<IReadOnlyList<MicrosoftEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw Microsoft email messages for one conversation window.
    /// </summary>
    public Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw LinkedIn messages for one conversation window.
    /// </summary>
    public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw Microsoft calendar event for the specified identifier.
    /// </summary>
    public Task<MicrosoftEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw Microsoft contact for the specified identifier.
    /// </summary>
    public Task<MicrosoftContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the raw LinkedIn connection row for the specified profile URL.
    /// </summary>
    public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default);
}
