using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Provides manifest-driven access to the raw Evelyn SQLite database.
/// </summary>
public sealed class SqliteEvelynRawRepository(string databasePath)
    : SqliteManifestRepository(databasePath), IEvelynRawRepository
{
    /// <summary>
    /// Loads the raw snapshot used by convert and enrich workflows.
    /// </summary>
    /// <param name="cancellationToken">Cancels snapshot loading.</param>
    /// <returns>The raw snapshot used by the convert and enrich workflows.</returns>
    public async Task<EnrichmentSnapshot> LoadRawEnrichmentSnapshotAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();

        var contacts = await ReadAllAsync(
            connection,
            """
            SELECT
                ContactId,
                DisplayName,
                GivenName,
                Surname,
                CompanyName,
                JobTitle,
                PersonalNotes,
                MobilePhone,
                BusinessPhonesJson,
                HomePhonesJson,
                EmailAddressesJson,
                CategoriesJson,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc
            FROM Contact
            ORDER BY COALESCE(LastModifiedAtUtc, CreatedAtUtc, ContactId)
            """,
            static reader => new ContactRecord(reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                GetStringOrNull(reader, 14)),
            cancellationToken);

        var linkedInConnections = await ReadAllAsync(
            connection,
            """
            SELECT
                ProfileUrl,
                FirstName,
                LastName,
                FullName,
                Company,
                Position,
                ConnectedOn,
                EmailAddress
            FROM LinkedInConnection
            ORDER BY COALESCE(ConnectedOn, ProfileUrl)
            """,
            static reader => new LinkedInConnectionRecord(reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7)),
            cancellationToken);

        var linkedInMessages = await ReadAllAsync(
            connection,
            """
            SELECT
                Id,
                ConversationId,
                SentAtUtc,
                Subject,
                ConversationTitle,
                Folder,
                FromName,
                ToName,
                SenderProfileUrl,
                RecipientProfileUrlsJson,
                Content
            FROM LinkedInMessage
            ORDER BY ConversationId, SentAtUtc, Id
            """,
            static reader => new LinkedInMessageRecord(reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10)),
            cancellationToken);

        var emailMessages = await ReadAllAsync(
            connection,
            """
            SELECT
                MessageId,
                ConversationId,
                Subject,
                BodyPreview,
                BodyContent,
                BodyText,
                FromName,
                FromAddress,
                SenderName,
                SenderAddress,
                SentAtUtc,
                ReceivedAtUtc,
                ChangeKey,
                CreatedAtUtc,
                ParticipantsJson
            FROM EmailMessage
            WHERE ConversationId IS NOT NULL
            ORDER BY ConversationId, COALESCE(SentAtUtc, ReceivedAtUtc, CreatedAtUtc), MessageId
            """,
            static reader => new EmailMessageRecord(reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                DeserializeEmbeddedList<EmailMessageRecord.Participant>(reader, 14)),
            cancellationToken);

        var calendarEvents = await ReadAllAsync(
            connection,
            """
            SELECT
                EventId,
                Subject,
                BodyPreview,
                BodyContent,
                BodyText,
                OrganizerName,
                OrganizerAddress,
                StartAtUtc,
                EndAtUtc,
                IsAllDay,
                IsCancelled,
                LocationDisplayName,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc,
                AttendeesJson
            FROM CalendarEvent
            ORDER BY COALESCE(StartAtUtc, CreatedAtUtc, EventId)
            """,
            static reader => new CalendarEventRecord(reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetBoolean(reader, 9),
                GetBoolean(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                GetStringOrNull(reader, 14),
                DeserializeEmbeddedList<CalendarEventRecord.Attendee>(reader, 15)),
            cancellationToken);

        return new EnrichmentSnapshot(contacts, linkedInConnections, linkedInMessages, emailMessages, calendarEvents);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadAllAsync(
            connection,
            """
            SELECT
                MessageId,
                ConversationId,
                Subject,
                BodyPreview,
                BodyContent,
                BodyText,
                FromName,
                FromAddress,
                SenderName,
                SenderAddress,
                SentAtUtc,
                ReceivedAtUtc,
                ChangeKey,
                CreatedAtUtc,
                ParticipantsJson
            FROM EmailMessage
            WHERE ConversationId = @conversationId
              AND (@firstUtc IS NULL OR COALESCE(SentAtUtc, ReceivedAtUtc, CreatedAtUtc) >= @firstUtc)
              AND (@lastUtc IS NULL OR COALESCE(SentAtUtc, ReceivedAtUtc, CreatedAtUtc) <= @lastUtc)
            ORDER BY COALESCE(SentAtUtc, ReceivedAtUtc, CreatedAtUtc), MessageId
            """,
            static reader => new EmailMessageRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                DeserializeEmbeddedList<EmailMessageRecord.Participant>(reader, 14)),
            cancellationToken,
            ("@conversationId", conversationId),
            ("@firstUtc", firstUtc),
            ("@lastUtc", lastUtc));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadAllAsync(
            connection,
            """
            SELECT
                Id,
                ConversationId,
                SentAtUtc,
                Subject,
                ConversationTitle,
                Folder,
                FromName,
                ToName,
                SenderProfileUrl,
                RecipientProfileUrlsJson,
                Content
            FROM LinkedInMessage
            WHERE ConversationId = @conversationId
              AND (@firstUtc IS NULL OR SentAtUtc >= @firstUtc)
              AND (@lastUtc IS NULL OR SentAtUtc <= @lastUtc)
            ORDER BY SentAtUtc, Id
            """,
            static reader => new LinkedInMessageRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10)),
            cancellationToken,
            ("@conversationId", conversationId),
            ("@firstUtc", firstUtc),
            ("@lastUtc", lastUtc));
    }

    /// <inheritdoc />
    public async Task<CalendarEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                EventId,
                Subject,
                BodyPreview,
                BodyContent,
                BodyText,
                OrganizerName,
                OrganizerAddress,
                StartAtUtc,
                EndAtUtc,
                IsAllDay,
                IsCancelled,
                LocationDisplayName,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc,
                AttendeesJson
            FROM CalendarEvent
            WHERE EventId = @eventId
            """,
            static reader => new CalendarEventRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetBoolean(reader, 9),
                GetBoolean(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                GetStringOrNull(reader, 14),
                DeserializeEmbeddedList<CalendarEventRecord.Attendee>(reader, 15)),
            cancellationToken,
            ("@eventId", eventId));
    }

    /// <inheritdoc />
    public async Task<ContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                ContactId,
                DisplayName,
                GivenName,
                Surname,
                CompanyName,
                JobTitle,
                PersonalNotes,
                MobilePhone,
                BusinessPhonesJson,
                HomePhonesJson,
                EmailAddressesJson,
                CategoriesJson,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc
            FROM Contact
            WHERE ContactId = @contactId
            """,
            static reader => new ContactRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetStringOrNull(reader, 8),
                GetStringOrNull(reader, 9),
                GetStringOrNull(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12),
                GetStringOrNull(reader, 13),
                GetStringOrNull(reader, 14)),
            cancellationToken,
            ("@contactId", contactId));
    }

    /// <inheritdoc />
    public async Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                ProfileUrl,
                FirstName,
                LastName,
                FullName,
                Company,
                Position,
                ConnectedOn,
                EmailAddress
            FROM LinkedInConnection
            WHERE ProfileUrl = @profileUrl COLLATE NOCASE
            """,
            static reader => new LinkedInConnectionRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7)),
            cancellationToken,
            ("@profileUrl", profileUrl));
    }

    private static async Task<List<T>> ReadAllAsync<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        var results = new List<T>();
        await using var command = CreateCommand(connection, transaction: null, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(map(reader));
        }

        return results;
    }

    private static async Task<T?> ReadSingleOrDefaultAsync<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction: null, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? map(reader) : default;
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static string? GetStringOrNull(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static bool GetBoolean(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetInt64(ordinal) != 0;

    private static IReadOnlyList<T> DeserializeEmbeddedList<T>(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return [];
        }

        string json = reader.GetString(ordinal);
        return string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<T>>(json) ?? [];
    }
}
