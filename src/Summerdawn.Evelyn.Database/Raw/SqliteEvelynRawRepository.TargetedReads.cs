using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

public sealed partial class SqliteEvelynRawRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RawEmailMessageRecord>> LoadEmailMessagesAsync(
        string conversationId,
        string? firstUtc,
        string? lastUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadAllAsync(
            connection,
            """
            SELECT
                message_id,
                conversation_id,
                subject,
                body_preview,
                body_content,
                from_name,
                from_address,
                sender_name,
                sender_address,
                sent_at_utc,
                received_at_utc,
                created_at_utc
            FROM email_messages
            WHERE conversation_id = @conversationId
              AND (@firstUtc IS NULL OR COALESCE(sent_at_utc, received_at_utc, created_at_utc) >= @firstUtc)
              AND (@lastUtc IS NULL OR COALESCE(sent_at_utc, received_at_utc, created_at_utc) <= @lastUtc)
            ORDER BY COALESCE(sent_at_utc, received_at_utc, created_at_utc), message_id
            """,
            static reader => new RawEmailMessageRecord(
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
                GetStringOrNull(reader, 11)),
            cancellationToken,
            ("@conversationId", conversationId),
            ("@firstUtc", firstUtc),
            ("@lastUtc", lastUtc));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RawEmailParticipantRecord>> LoadEmailParticipantsAsync(
        IReadOnlyCollection<string> messageIds,
        CancellationToken cancellationToken = default)
    {
        if (messageIds.Count == 0)
        {
            return Array.Empty<RawEmailParticipantRecord>();
        }

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        string[] placeholders = new string[messageIds.Count];
        int index = 0;
        foreach (string messageId in messageIds)
        {
            string parameterName = $"@messageId{index}";
            placeholders[index] = parameterName;
            command.Parameters.AddWithValue(parameterName, messageId);
            index++;
        }

        command.CommandText =
            $"""
             SELECT
                 message_id,
                 role,
                 display_name,
                 address,
                 ordinal
             FROM email_participants
             WHERE message_id IN ({string.Join(", ", placeholders)})
             ORDER BY message_id, ordinal, id
             """;

        var results = new List<RawEmailParticipantRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new RawEmailParticipantRecord(
                reader.GetString(0),
                reader.GetString(1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                reader.GetInt32(4)));
        }

        return results;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RawLinkedInMessageRecord>> LoadLinkedInMessagesAsync(
        string conversationId,
        string? firstUtc,
        string? lastUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadAllAsync(
            connection,
            """
            SELECT
                id,
                conversation_id,
                sent_at_utc,
                subject,
                conversation_title,
                folder,
                from_name,
                to_name,
                sender_profile_url,
                recipient_profile_urls_json,
                content
            FROM linkedin_messages
            WHERE conversation_id = @conversationId
              AND (@firstUtc IS NULL OR sent_at_utc >= @firstUtc)
              AND (@lastUtc IS NULL OR sent_at_utc <= @lastUtc)
            ORDER BY sent_at_utc, id
            """,
            static reader => new RawLinkedInMessageRecord(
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
    public async Task<RawCalendarEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                event_id,
                subject,
                body_preview,
                body_content,
                organizer_name,
                organizer_address,
                start_at_utc,
                end_at_utc,
                is_all_day,
                is_cancelled,
                location_display_name,
                created_at_utc,
                last_modified_at_utc
            FROM calendar_events
            WHERE event_id = @eventId
            """,
            static reader => new RawCalendarEventRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                GetStringOrNull(reader, 6),
                GetStringOrNull(reader, 7),
                GetBoolean(reader, 8),
                GetBoolean(reader, 9),
                GetStringOrNull(reader, 10),
                GetStringOrNull(reader, 11),
                GetStringOrNull(reader, 12)),
            cancellationToken,
            ("@eventId", eventId));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RawCalendarAttendeeRecord>> LoadCalendarAttendeesAsync(
        string eventId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadAllAsync(
            connection,
            """
            SELECT
                event_id,
                role,
                display_name,
                address,
                response_status,
                response_time_utc,
                ordinal
            FROM calendar_attendees
            WHERE event_id = @eventId
            ORDER BY ordinal, id
            """,
            static reader => new RawCalendarAttendeeRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                reader.GetInt32(6)),
            cancellationToken,
            ("@eventId", eventId));
    }

    /// <inheritdoc />
    public async Task<RawContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                contact_id,
                display_name,
                given_name,
                surname,
                company_name,
                job_title,
                personal_notes,
                mobile_phone,
                business_phones_json,
                home_phones_json,
                email_addresses_json,
                categories_json,
                created_at_utc,
                last_modified_at_utc
            FROM contacts
            WHERE contact_id = @contactId
            """,
            static reader => new RawContactRecord(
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
                GetStringOrNull(reader, 13)),
            cancellationToken,
            ("@contactId", contactId));
    }

    /// <inheritdoc />
    public async Task<RawLinkedInConnectionRecord?> LoadLinkedInConnectionAsync(
        string profileUrl,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        return await ReadSingleOrDefaultAsync(
            connection,
            """
            SELECT
                profile_url,
                first_name,
                last_name,
                full_name,
                company,
                position,
                connected_on,
                email_address
            FROM linkedin_connections
            WHERE profile_url = @profileUrl COLLATE NOCASE
            """,
            static reader => new RawLinkedInConnectionRecord(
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

    private static async Task<T?> ReadSingleOrDefaultAsync<T>(
        SqliteConnection connection,
        string sql,
        Func<SqliteDataReader, T> map,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction: null, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? map(reader) : default;
    }
}
