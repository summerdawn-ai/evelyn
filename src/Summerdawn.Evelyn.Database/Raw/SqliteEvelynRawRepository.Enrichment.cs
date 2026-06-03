using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

public sealed partial class SqliteEvelynRawRepository
{
    public async Task<RawEnrichmentSnapshot> LoadRawEnrichmentSnapshotAsync(
        string rawDatabasePath,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenSnapshotConnection(rawDatabasePath);

        var contacts = await ReadAllAsync(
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
            ORDER BY COALESCE(last_modified_at_utc, created_at_utc, contact_id)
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
            cancellationToken);

        var linkedInConnections = await ReadAllAsync(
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
            ORDER BY COALESCE(connected_on, profile_url)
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
            cancellationToken);

        var linkedInMessages = await ReadAllAsync(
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
            ORDER BY conversation_id, sent_at_utc, id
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
            cancellationToken);

        var emailMessages = await ReadAllAsync(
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
            WHERE conversation_id IS NOT NULL
            ORDER BY conversation_id, COALESCE(sent_at_utc, received_at_utc, created_at_utc), message_id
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
            cancellationToken);

        var emailParticipants = await ReadAllAsync(
            connection,
            """
            SELECT
                message_id,
                role,
                display_name,
                address,
                ordinal
            FROM email_participants
            ORDER BY message_id, ordinal, id
            """,
            static reader => new RawEmailParticipantRecord(
                reader.GetString(0),
                reader.GetString(1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                reader.GetInt32(4)),
            cancellationToken);

        var calendarEvents = await ReadAllAsync(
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
            ORDER BY COALESCE(start_at_utc, created_at_utc, event_id)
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
            cancellationToken);

        var calendarAttendees = await ReadAllAsync(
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
            ORDER BY event_id, ordinal, id
            """,
            static reader => new RawCalendarAttendeeRecord(
                reader.GetString(0),
                GetStringOrNull(reader, 1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                GetStringOrNull(reader, 4),
                GetStringOrNull(reader, 5),
                reader.GetInt32(6)),
            cancellationToken);

        return new RawEnrichmentSnapshot(
            contacts,
            linkedInConnections,
            linkedInMessages,
            emailMessages,
            emailParticipants,
            calendarEvents,
            calendarAttendees);
    }

    private static async Task<List<T>> ReadAllAsync<T>(
        SqliteConnection connection,
        string sql,
        Func<SqliteDataReader, T> map,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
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

    private static SqliteCommand CreateCommand(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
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

    private static SqliteConnection OpenSnapshotConnection(string rawDatabasePath)
    {
        var connection = new SqliteConnection($"Data Source={rawDatabasePath};Foreign Keys=True;Pooling=False;");
        connection.Open();
        return connection;
    }
}
