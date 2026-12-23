using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Provides manifest-driven access to the raw Evelyn SQLite database.
/// </summary>
public class SqliteEvelynRawRepository(string databasePath) : SqliteRepository(databasePath), IEvelynRawRepository
{
    // Keep the received-time preference and placeholder fallback in sync with GetCanonicalTimestampUtc.
    private const string EmailTimestampSql = "CASE WHEN ReceivedAtUtc >= '1970-01-01' THEN ReceivedAtUtc ELSE COALESCE(SentAtUtc, CreatedAtUtc) END";

    /// <inheritdoc />
    public async Task<IReadOnlyList<MicrosoftContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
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
            FROM MicrosoftContact
            ORDER BY COALESCE(LastModifiedAtUtc, CreatedAtUtc, ContactId)
            """,
            MapContactRecord,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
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
            MapLinkedInConnectionRecord,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
            $"""
            SELECT
                MessageId,
                ConversationId,
                Subject,
                BodyPreview,
                FromName,
                FromAddress,
                SenderName,
                SenderAddress,
                SentAtUtc,
                ReceivedAtUtc,
                ChangeKey,
                CreatedAtUtc,
                ParticipantsJson
            FROM MicrosoftEmail
            WHERE ConversationId IS NOT NULL
            ORDER BY ConversationId, {EmailTimestampSql}, MessageId
            """,
            MapEmailMessageRecord,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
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
            MapLinkedInMessageRecord,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MicrosoftEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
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
                IsOrganizer,
                LocationDisplayName,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc,
                AttendeesJson
            FROM MicrosoftEvent
            ORDER BY COALESCE(StartAtUtc, CreatedAtUtc, EventId)
            """,
            MapCalendarEventRecord,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MicrosoftEmailRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
            $"""
            SELECT
                MessageId,
                ConversationId,
                Subject,
                BodyPreview,
                FromName,
                FromAddress,
                SenderName,
                SenderAddress,
                SentAtUtc,
                ReceivedAtUtc,
                ChangeKey,
                CreatedAtUtc,
                ParticipantsJson
            FROM MicrosoftEmail
            WHERE ConversationId = @conversationId
              AND ({EmailTimestampSql} IS NULL OR (
                  (@firstUtc IS NULL OR {EmailTimestampSql} >= @firstUtc)
                  AND (@lastUtc IS NULL OR {EmailTimestampSql} <= @lastUtc)))
            ORDER BY {EmailTimestampSql}, MessageId
            """,
            MapEmailMessageRecord,
            cancellationToken,
            ("@conversationId", conversationId),
            ("@firstUtc", DecanonicalizeTimestamp(firstUtc)),
            ("@lastUtc", DecanonicalizeTimestamp(lastUtc, upperBound: true)));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default)
    {
        return await ReadAllAsync(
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
            MapLinkedInMessageRecord,
            cancellationToken,
            ("@conversationId", conversationId),
            ("@firstUtc", DecanonicalizeTimestamp(firstUtc)),
            ("@lastUtc", DecanonicalizeTimestamp(lastUtc, upperBound: true)));
    }

    /// <inheritdoc />
    public async Task<MicrosoftEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        return await ReadSingleOrDefaultAsync(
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
                IsOrganizer,
                LocationDisplayName,
                ChangeKey,
                CreatedAtUtc,
                LastModifiedAtUtc,
                AttendeesJson
            FROM MicrosoftEvent
            WHERE EventId = @eventId
            """,
            MapCalendarEventRecord,
            cancellationToken,
            ("@eventId", eventId));
    }

    /// <inheritdoc />
    public async Task<MicrosoftContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        return await ReadSingleOrDefaultAsync(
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
            FROM MicrosoftContact
            WHERE ContactId = @contactId
            """,
            MapContactRecord,
            cancellationToken,
            ("@contactId", contactId));
    }

    /// <inheritdoc />
    public async Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        return await ReadSingleOrDefaultAsync(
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
            MapLinkedInConnectionRecord,
            cancellationToken,
            ("@profileUrl", profileUrl));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, int>> CountRowsByTableAsync(CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(
            """
            SELECT name
            FROM sqlite_master
            WHERE type = 'table'
              AND name NOT LIKE 'sqlite_%'
              AND name <> '__EFMigrationsHistory'
            ORDER BY name
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var tableCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken))
        {
            string tableName = reader.GetString(0);
            tableCounts[tableName] = await CountAsync(tableName, cancellationToken);
        }

        return tableCounts;
    }

    /// <summary>
    /// Loads one persisted run row by identifier.
    /// </summary>
    public async Task<RunRecord?> LoadRunAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        return await ReadSingleOrDefaultAsync(
            """
            SELECT Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Id = $id
            """,
            RunRecord.Read,
            cancellationToken,
            ("$id", runId.ToString("D")));
    }

    /// <summary>
    /// Formats a conversation window bound for comparison with whole-second timestamps in the raw database.
    /// </summary>
    /// <remarks>
    /// SQLite sorts the trailing <c>Z</c> after a decimal point, so a whole-second timestamp sorts after
    /// the same instant written with <c>.0000000Z</c>. An inclusive upper bound can also end one tick
    /// before the next second (<c>.9999999Z</c>) and must include the message at the start of that second.
    /// </remarks>
    private static string? DecanonicalizeTimestamp(string? value, bool upperBound = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string timestamp = value.Replace(".0000000Z", "Z", StringComparison.Ordinal);
        return upperBound ? timestamp.Replace(".9999999Z", "Z", StringComparison.Ordinal) : timestamp;
    }

    private async Task<List<T>> ReadAllAsync<T>(string sql, Func<SqliteDataReader, T> map, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        var results = new List<T>();
        await using var command = CreateCommand(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(map(reader));
        }

        return results;
    }

    private async Task<T?> ReadSingleOrDefaultAsync<T>(string sql, Func<SqliteDataReader, T> map, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? map(reader) : default;
    }

    private static MicrosoftContactRecord MapContactRecord(SqliteDataReader reader) => new(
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
        GetUtcTimestampOrNull(reader, 13),
        GetUtcTimestampOrNull(reader, 14));

    private static LinkedInConnectionRecord MapLinkedInConnectionRecord(SqliteDataReader reader) => new(
        reader.GetString(0),
        GetStringOrNull(reader, 1),
        GetStringOrNull(reader, 2),
        GetStringOrNull(reader, 3),
        GetStringOrNull(reader, 4),
        GetStringOrNull(reader, 5),
        GetDateOnlyOrNull(reader, 6),
        GetStringOrNull(reader, 7));

    private static MicrosoftEmailRecord MapEmailMessageRecord(SqliteDataReader reader) => new(
        reader.GetString(0),
        GetStringOrNull(reader, 1),
        GetStringOrNull(reader, 2),
        GetStringOrNull(reader, 3),
        GetStringOrNull(reader, 4),
        GetStringOrNull(reader, 5),
        GetStringOrNull(reader, 6),
        GetStringOrNull(reader, 7),
        GetUtcTimestampOrNull(reader, 8),
        GetUtcTimestampOrNull(reader, 9),
        GetStringOrNull(reader, 10),
        GetUtcTimestampOrNull(reader, 11),
        DeserializeEmbeddedList<MicrosoftEmailRecord.Participant>(reader, 12));

    private static LinkedInMessageRecord MapLinkedInMessageRecord(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetString(1),
        GetUtcTimestamp(reader, 2),
        GetStringOrNull(reader, 3),
        GetStringOrNull(reader, 4),
        GetStringOrNull(reader, 5),
        GetStringOrNull(reader, 6),
        GetStringOrNull(reader, 7),
        GetStringOrNull(reader, 8),
        GetStringOrNull(reader, 9),
        GetStringOrNull(reader, 10));

    private static MicrosoftEventRecord MapCalendarEventRecord(SqliteDataReader reader) => new(
        reader.GetString(0),
        GetStringOrNull(reader, 1),
        GetStringOrNull(reader, 2),
        GetStringOrNull(reader, 3),
        GetStringOrNull(reader, 4),
        GetStringOrNull(reader, 5),
        GetStringOrNull(reader, 6),
        GetUtcTimestampOrNull(reader, 7),
        GetUtcTimestampOrNull(reader, 8),
        GetBoolean(reader, 9),
        GetBoolean(reader, 10),
        GetBoolean(reader, 11),
        GetStringOrNull(reader, 12),
        GetStringOrNull(reader, 13),
        GetUtcTimestampOrNull(reader, 14),
        GetUtcTimestampOrNull(reader, 15),
        DeserializeEmbeddedList<MicrosoftEventRecord.Attendee>(reader, 16));

    private static string? GetStringOrNull(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static DateTime GetUtcTimestamp(SqliteDataReader reader, int ordinal) => NormalizeToUtc(DateTime.Parse(reader.GetString(ordinal)));

    internal static DateTime? GetUtcTimestampOrNull(SqliteDataReader reader, int ordinal)
    {
        string? value = GetStringOrNull(reader, ordinal);
        if (value is null || !DateTime.TryParse(value, out var parsed))
        {
            return null;
        }

        return NormalizeToUtc(parsed);
    }

    private static DateOnly? GetDateOnlyOrNull(SqliteDataReader reader, int ordinal)
    {
        string? value = GetStringOrNull(reader, ordinal);
        return value is null || !DateOnly.TryParse(value, out var parsed)
            ? null
            : parsed;
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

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
