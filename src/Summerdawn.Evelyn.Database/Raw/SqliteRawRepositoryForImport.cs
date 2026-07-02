using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

using HtmlAgilityPack;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Provides direct-import run persistence and page import helpers for the raw Evelyn SQLite database.
/// </summary>
public sealed class SqliteRawRepositoryForImport(string databasePath) : SqliteManifestRepository(databasePath), IRawRepositoryForImport
{
    private static readonly Regex CollapseWhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    /// <inheritdoc />
    public async Task<RunRecord> CreateRunAsync(SqliteConnection connection, string type, string detailsJson, CancellationToken cancellationToken = default)
    {
        await EnsureRunDetailsColumnAsync(connection, cancellationToken);

        var now = DateTime.UtcNow;
        var run = new RunRecord(Guid.NewGuid(), type, "Running", detailsJson, null, now, now);

        await using var command = CreateCommand(
            connection,
            transaction: null,
            """
            INSERT INTO Run (Id, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ($id, $type, $state, $details_json, $last_error_response_json, $created_at_utc, $updated_at_utc)
            """,
            ("$id", run.Id.ToString("D", CultureInfo.InvariantCulture)),
            ("$type", run.Type),
            ("$state", run.State),
            ("$details_json", run.DetailsJson),
            ("$last_error_response_json", DBNull.Value),
            ("$created_at_utc", run.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture)),
            ("$updated_at_utc", run.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture)));
        await command.ExecuteNonQueryAsync(cancellationToken);

        return run;
    }

    /// <inheritdoc />
    public async Task<RunRecord?> LoadRunAsync(SqliteConnection connection, Guid runId, CancellationToken cancellationToken = default)
    {
        await EnsureRunDetailsColumnAsync(connection, cancellationToken);

        await using var command = CreateCommand(
            connection,
            transaction: null,
            """
            SELECT Id, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Id = $id
            """,
            ("$id", runId.ToString("D", CultureInfo.InvariantCulture)));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRunRecord(reader) : null;
    }

    /// <inheritdoc />
    public async Task<RunRecord?> LoadLatestRunAsync(SqliteConnection connection, string type, IReadOnlyList<string> states, CancellationToken cancellationToken = default)
    {
        if (states.Count == 0)
        {
            return null;
        }

        await EnsureRunDetailsColumnAsync(connection, cancellationToken);

        string statePredicate = string.Join(" OR ", states.Select((_, index) => $"State = $state_{index}"));
        var parameters = new List<(string Name, object? Value)>
        {
            ("$type", type),
        };

        for (int i = 0; i < states.Count; i++)
        {
            parameters.Add(($"$state_{i}", states[i]));
        }

        await using var command = CreateCommand(
            connection,
            transaction: null,
            $"""
                        SELECT Id, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Type = $type
              AND ({statePredicate})
            ORDER BY UpdatedAtUtc DESC
            LIMIT 1
            """,
            parameters.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRunRecord(reader) : null;
    }

    /// <inheritdoc />
    public async Task UpdateRunAsync(SqliteConnection connection, Guid runId, string state, string detailsJson, string? lastErrorResponseJson,
        CancellationToken cancellationToken = default)
    {
        await EnsureRunDetailsColumnAsync(connection, cancellationToken);

        await using var command = CreateCommand(
            connection,
            transaction: null,
            """
            UPDATE Run
            SET State = $state,
                DetailsJson = $details_json,
                LastErrorResponseJson = $last_error_response_json,
                UpdatedAtUtc = $updated_at_utc
            WHERE Id = $id
            """,
            ("$id", runId.ToString("D", CultureInfo.InvariantCulture)),
            ("$state", state),
            ("$details_json", detailsJson),
            ("$last_error_response_json", lastErrorResponseJson),
            ("$updated_at_utc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<int> ImportMicrosoftPageAsync(SqliteConnection connection, string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default) =>
        resource switch
        {
            "email" => ImportMicrosoftEmailPageAsync(connection, sourceRunReference, root, cancellationToken),
            "calendar" => ImportMicrosoftEventPageAsync(connection, sourceRunReference, root, cancellationToken),
            _ => ImportMicrosoftContactPageAsync(connection, sourceRunReference, root, cancellationToken),
        };

    /// <inheritdoc />
    public Task<int> ImportLinkedInPageAsync(SqliteConnection connection, string sourceRunReference, string resource, JsonElement root, CancellationToken cancellationToken = default) =>
        resource switch
        {
            "inbox" => ImportLinkedInMessagePageAsync(connection, sourceRunReference, root, cancellationToken),
            _ => ImportLinkedInConnectionPageAsync(connection, sourceRunReference, root, cancellationToken),
        };

    /// <summary>
    /// Upgrades older raw databases that still use the legacy <c>PayloadJson</c> column name.
    /// </summary>
    private static async Task EnsureRunDetailsColumnAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(Run)";

        bool hasPayloadJson = false;
        bool hasDetailsJson = false;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string columnName = reader.GetString(1);
            hasPayloadJson |= string.Equals(columnName, "PayloadJson", StringComparison.OrdinalIgnoreCase);
            hasDetailsJson |= string.Equals(columnName, "DetailsJson", StringComparison.OrdinalIgnoreCase);
        }

        if (!hasPayloadJson || hasDetailsJson)
        {
            return;
        }

        await using var renameCommand = connection.CreateCommand();
        renameCommand.CommandText = "ALTER TABLE Run RENAME COLUMN PayloadJson TO DetailsJson";
        await renameCommand.ExecuteNonQueryAsync(cancellationToken);
    }

    private static RunRecord MapRunRecord(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        NormalizeToUtc(DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture)),
        NormalizeToUtc(DateTime.Parse(reader.GetString(6), CultureInfo.InvariantCulture)));

    private static async Task<int> ImportMicrosoftEmailPageAsync(SqliteConnection connection, string runFolder, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftEmail (
                MessageId, ConversationId, InternetMessageId, Subject,
                BodyPreview,
                FromName, FromAddress, SenderName, SenderAddress, SentAtUtc, ReceivedAtUtc, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, ParticipantsJson, SourceRunFolder, RawJson
            )VALUES (
                $message_id, $conversation_id, $internet_message_id, $subject,
                $body_preview,
                $from_name, $from_address, $sender_name, $sender_address,
                $sent_at_utc, $received_at_utc, $change_key, $created_at_utc, $last_modified_at_utc,
                $participants_json, $source_run_folder, $raw_json
            )
            """;
        AddParams(command, "$message_id", "$conversation_id", "$internet_message_id", "$subject",
            "$body_preview",
            "$from_name", "$from_address", "$sender_name", "$sender_address",
            "$sent_at_utc", "$received_at_utc", "$change_key", "$created_at_utc", "$last_modified_at_utc",
            "$participants_json",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var message in values.EnumerateArray())
        {
            string? messageId = Str(message, "id");
            if (messageId is null)
            {
                continue;
            }

            GetEmailAddress(message, "from", out string? fromName, out string? fromAddress);
            GetEmailAddress(message, "sender", out string? senderName, out string? senderAddress);

            SetParams(command,
                "$message_id", messageId,
                "$conversation_id", Str(message, "conversationId"),
                "$internet_message_id", Str(message, "internetMessageId"),
                "$subject", Str(message, "subject"),
                "$body_preview", Str(message, "bodyPreview"),
                "$from_name", fromName,
                "$from_address", fromAddress,
                "$sender_name", senderName,
                "$sender_address", senderAddress,
                "$sent_at_utc", Str(message, "sentDateTime"),
                "$received_at_utc", Str(message, "receivedDateTime"),
                "$change_key", Str(message, "changeKey"),
                "$created_at_utc", Str(message, "createdDateTime"),
                "$last_modified_at_utc", Str(message, "lastModifiedDateTime"),
                "$participants_json", CreateEmailParticipantsJson(message),
                "$source_run_folder", runFolder,
                "$raw_json", message.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private static async Task<int> ImportMicrosoftEventPageAsync(SqliteConnection connection, string runFolder, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftEvent (
                EventId, IcalUid, SeriesMasterId, Type, Subject, BodyPreview,
                BodyContentType, BodyContent, BodyText,
                OrganizerName, OrganizerAddress, StartAtUtc, EndAtUtc, StartTimezone, EndTimezone, IsAllDay,
                IsCancelled, IsOrganizer, ShowAs, LocationDisplayName, CategoriesJson, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, AttendeesJson, SourceRunFolder, RawJson) VALUES (
                $event_id, $ical_uid, $series_master_id, $type,
                $subject, $body_preview,
                $body_content_type, $body_content, $body_text,
                $organizer_name, $organizer_address,
                $start_at_utc, $end_at_utc, $start_timezone, $end_timezone,
                $is_all_day, $is_cancelled, $is_organizer, $show_as,
                $location_display_name, $categories_json,
                $change_key, $created_at_utc, $last_modified_at_utc, $attendees_json,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(command,
            "$event_id", "$ical_uid", "$series_master_id", "$type",
            "$subject", "$body_preview",
            "$body_content_type", "$body_content", "$body_text",
            "$organizer_name", "$organizer_address",
            "$start_at_utc", "$end_at_utc", "$start_timezone", "$end_timezone",
            "$is_all_day", "$is_cancelled", "$is_organizer", "$show_as",
            "$location_display_name", "$categories_json",
            "$change_key", "$created_at_utc", "$last_modified_at_utc", "$attendees_json",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var calendarEvent in values.EnumerateArray())
        {
            string? eventId = Str(calendarEvent, "id");
            if (eventId is null)
            {
                continue;
            }

            GetEmailAddress(calendarEvent, "organizer", out string? organizerName, out string? organizerAddress);

            string? startAt = null;
            string? startTimezone = null;
            string? endAt = null;
            string? endTimezone = null;
            if (calendarEvent.TryGetProperty("start", out var start))
            {
                startAt = Str(start, "dateTime");
                startTimezone = Str(start, "timeZone");
            }

            if (calendarEvent.TryGetProperty("end", out var end))
            {
                endAt = Str(end, "dateTime");
                endTimezone = Str(end, "timeZone");
            }

            string? locationDisplayName = null;
            if (calendarEvent.TryGetProperty("location", out var location))
            {
                locationDisplayName = Str(location, "displayName");
            }

            string? bodyContentType = null;
            string? bodyContent = null;
            string? bodyText = null;
            if (calendarEvent.TryGetProperty("body", out var body))
            {
                bodyContentType = Str(body, "contentType");
                bodyContent = Str(body, "content");
                bodyText = ExtractPlainText(bodyContentType, bodyContent);
            }

            string? categoriesJson = calendarEvent.TryGetProperty("categories", out var categories)
                ? categories.GetRawText()
                : null;

            SetParams(command,
                "$event_id", eventId,
                "$ical_uid", Str(calendarEvent, "iCalUId"),
                "$series_master_id", Str(calendarEvent, "seriesMasterId"),
                "$type", Str(calendarEvent, "type"),
                "$subject", Str(calendarEvent, "subject"),
                "$body_preview", Str(calendarEvent, "bodyPreview"),
                "$body_content_type", bodyContentType,
                "$body_content", bodyContent,
                "$body_text", bodyText,
                "$organizer_name", organizerName,
                "$organizer_address", organizerAddress,
                "$start_at_utc", startAt,
                "$end_at_utc", endAt,
                "$start_timezone", startTimezone,
                "$end_timezone", endTimezone,
                "$is_all_day", Bool(calendarEvent, "isAllDay"),
                "$is_cancelled", Bool(calendarEvent, "isCancelled"),
                "$is_organizer", Bool(calendarEvent, "isOrganizer"),
                "$show_as", Str(calendarEvent, "showAs"),
                "$location_display_name", locationDisplayName,
                "$categories_json", categoriesJson,
                "$change_key", Str(calendarEvent, "changeKey"),
                "$created_at_utc", Str(calendarEvent, "createdDateTime"),
                "$last_modified_at_utc", Str(calendarEvent, "lastModifiedDateTime"),
                "$attendees_json", CreateCalendarAttendeesJson(calendarEvent),
                "$source_run_folder", runFolder,
                "$raw_json", calendarEvent.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private static async Task<int> ImportMicrosoftContactPageAsync(SqliteConnection connection, string runFolder, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftContact (
                ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone,
                BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey,
                CreatedAtUtc, LastModifiedAtUtc, SourceRunFolder, RawJson) VALUES (
                $contact_id, $display_name, $given_name, $surname,
                $company_name, $job_title, $personal_notes, $mobile_phone,
                $business_phones_json, $home_phones_json, $email_addresses_json,
                $categories_json, $change_key,
                $created_at_utc, $last_modified_at_utc,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(command,
            "$contact_id", "$display_name", "$given_name", "$surname",
            "$company_name", "$job_title", "$personal_notes", "$mobile_phone",
            "$business_phones_json", "$home_phones_json", "$email_addresses_json",
            "$categories_json", "$change_key",
            "$created_at_utc", "$last_modified_at_utc",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var contact in values.EnumerateArray())
        {
            string? contactId = Str(contact, "id");
            if (contactId is null)
            {
                continue;
            }

            SetParams(command,
                "$contact_id", contactId,
                "$display_name", Str(contact, "displayName"),
                "$given_name", Str(contact, "givenName"),
                "$surname", Str(contact, "surname"),
                "$company_name", Str(contact, "companyName"),
                "$job_title", Str(contact, "jobTitle"),
                "$personal_notes", Str(contact, "personalNotes"),
                "$mobile_phone", Str(contact, "mobilePhone"),
                "$business_phones_json", RawOrNull(contact, "businessPhones"),
                "$home_phones_json", RawOrNull(contact, "homePhones"),
                "$email_addresses_json", RawOrNull(contact, "emailAddresses"),
                "$categories_json", RawOrNull(contact, "categories"),
                "$change_key", Str(contact, "changeKey"),
                "$created_at_utc", Str(contact, "createdDateTime"),
                "$last_modified_at_utc", Str(contact, "lastModifiedDateTime"),
                "$source_run_folder", runFolder,
                "$raw_json", contact.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private static async Task<int> ImportLinkedInConnectionPageAsync(SqliteConnection connection, string runFolder, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO LinkedInConnection (
                ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn, EmailAddress,
                SourceRunFolder, RawJson) VALUES (
                $profile_url, $first_name, $last_name, $full_name,
                $company, $position, $connected_on, $email_address,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(command,
            "$profile_url", "$first_name", "$last_name", "$full_name",
            "$company", "$position", "$connected_on", "$email_address",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var element in elements.EnumerateArray())
        {
            if (!element.TryGetProperty("snapshotData", out var snapshotArray))
            {
                continue;
            }

            foreach (var snapshot in snapshotArray.EnumerateArray())
            {
                string? profileUrl = Str(snapshot, "URL");
                if (string.IsNullOrWhiteSpace(profileUrl))
                {
                    continue;
                }

                string? firstName = Str(snapshot, "First Name");
                string? lastName = Str(snapshot, "Last Name");
                string? connectedOn = ParseLinkedInDate(Str(snapshot, "Connected On"));

                SetParams(command,
                    "$profile_url", profileUrl,
                    "$first_name", firstName,
                    "$last_name", lastName,
                    "$full_name", string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName) ? null : $"{firstName} {lastName}".Trim(),
                    "$company", Str(snapshot, "Company"),
                    "$position", Str(snapshot, "Position"),
                    "$connected_on", connectedOn,
                    "$email_address", Str(snapshot, "Email Address"),
                    "$source_run_folder", runFolder,
                    "$raw_json", snapshot.GetRawText());
                await command.ExecuteNonQueryAsync(cancellationToken);
                count++;
            }
        }

        return count;
    }

    private static async Task<int> ImportLinkedInMessagePageAsync(SqliteConnection connection, string runFolder, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO LinkedInMessage (
                ConversationId, SentAtUtc, Subject, ConversationTitle, Folder, FromName, ToName,
                SenderProfileUrl, RecipientProfileUrlsJson, AttachmentsJson, Content, SourceRunFolder, RawJson
            )VALUES (
                $conversation_id, $sent_at_utc, $subject, $conversation_title, $folder,
                $from_name, $to_name, $sender_profile_url,
                $recipient_profile_urls_json, $attachments_json, $content,
                $source_run_folder, $raw_json
            )
            ON CONFLICT (ConversationId, SentAtUtc, SenderProfileUrl, FromName) DO UPDATE SET
                Subject = excluded.Subject,
                ConversationTitle = excluded.ConversationTitle,
                Folder = excluded.Folder,
                ToName = excluded.ToName,
                RecipientProfileUrlsJson = excluded.RecipientProfileUrlsJson,
                AttachmentsJson = excluded.AttachmentsJson,
                Content = excluded.Content,
                SourceRunFolder = excluded.SourceRunFolder,
                RawJson = excluded.RawJson
            """;
        AddParams(command,
            "$conversation_id", "$sent_at_utc", "$subject", "$conversation_title", "$folder",
            "$from_name", "$to_name", "$sender_profile_url",
            "$recipient_profile_urls_json", "$attachments_json", "$content",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var element in elements.EnumerateArray())
        {
            if (!element.TryGetProperty("snapshotData", out var snapshotArray))
            {
                continue;
            }

            foreach (var snapshot in snapshotArray.EnumerateArray())
            {
                string? conversationId = Str(snapshot, "CONVERSATION ID");
                if (string.IsNullOrWhiteSpace(conversationId))
                {
                    continue;
                }

                string? dateRaw = Str(snapshot, "DATE");
                string? sentAt = ParseLinkedInMessageDate(dateRaw);
                string recipientProfileUrlsJson = SerializeStringListToJson(Str(snapshot, "RECIPIENT PROFILE URLS"));
                string attachmentsJson = SerializeStringListToJson(Str(snapshot, "ATTACHMENTS"));

                SetParams(command,
                    "$conversation_id", conversationId,
                    "$sent_at_utc", sentAt ?? dateRaw,
                    "$subject", Str(snapshot, "SUBJECT"),
                    "$conversation_title", Str(snapshot, "CONVERSATION TITLE"),
                    "$folder", Str(snapshot, "FOLDER"),
                    "$from_name", Str(snapshot, "FROM"),
                    "$to_name", Str(snapshot, "TO"),
                    "$sender_profile_url", Str(snapshot, "SENDER PROFILE URL"),
                    "$recipient_profile_urls_json", recipientProfileUrlsJson,
                    "$attachments_json", attachmentsJson,
                    "$content", Str(snapshot, "CONTENT"),
                    "$source_run_folder", runFolder,
                    "$raw_json", snapshot.GetRawText());
                await command.ExecuteNonQueryAsync(cancellationToken);
                count++;
            }
        }

        return count;
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        if (transaction is not null)
        {
            command.Transaction = transaction;
        }

        command.CommandText = sql;
        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static void AddParams(SqliteCommand command, params string[] names)
    {
        foreach (string name in names)
        {
            command.Parameters.Add(name, SqliteType.Text);
        }
    }

    private static void SetParams(SqliteCommand command, params object?[] pairs)
    {
        for (int i = 0; i < pairs.Length - 1; i += 2)
        {
            string name = (string)pairs[i]!;
            object? value = pairs[i + 1];
            command.Parameters[name].Value = value ?? DBNull.Value;
        }
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static int Bool(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.True ? 1 : 0;

    private static string? RawOrNull(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) ? value.GetRawText() : null;

    private static string? Str(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) ? value.GetString() : null;

    private static void GetEmailAddress(JsonElement parent, string propertyName, out string? name, out string? address)
    {
        name = null;
        address = null;
        if (!parent.TryGetProperty(propertyName, out var holder) || !holder.TryGetProperty("emailAddress", out var emailAddress))
        {
            return;
        }

        name = Str(emailAddress, "name");
        address = Str(emailAddress, "address");
    }

    private static void GetEmailAddressFromItem(JsonElement item, out string? name, out string? address)
    {
        name = null;
        address = null;
        if (!item.TryGetProperty("emailAddress", out var emailAddress))
        {
            return;
        }

        name = Str(emailAddress, "name");
        address = Str(emailAddress, "address");
    }

    private static string? ParseLinkedInDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return DateTime.TryParseExact(raw.Trim(), "dd MMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : raw;
    }

    private static string? ParseLinkedInMessageDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string normalized = raw.Trim().Replace(" UTC", "Z").Replace(' ', 'T');
        return DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var value)
            ? value.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            : raw;
    }

    private static string SerializeStringListToJson(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "[]";
        }

        string[] parts = raw.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return "[" + string.Join(",", parts.Select(part => JsonSerializer.Serialize(part))) + "]";
    }

    private static string CreateEmailParticipantsJson(JsonElement message)
    {
        var participants = new List<MicrosoftEmailRecord.Participant>();
        AddSingleEmailParticipant(participants, "From", message, "from", 0);
        AddSingleEmailParticipant(participants, "Sender", message, "sender", 0);
        AddEmailRecipientArray(participants, "To", message, "toRecipients");
        AddEmailRecipientArray(participants, "Cc", message, "ccRecipients");
        AddEmailRecipientArray(participants, "Bcc", message, "bccRecipients");
        return JsonSerializer.Serialize(participants);
    }

    private static void AddSingleEmailParticipant(List<MicrosoftEmailRecord.Participant> participants, string role, JsonElement message, string propertyName, int ordinal)
    {
        GetEmailAddress(message, propertyName, out string? name, out string? address);
        if (name is null && address is null)
        {
            return;
        }

        participants.Add(new MicrosoftEmailRecord.Participant(role, name, address, ordinal));
    }

    private static void AddEmailRecipientArray(List<MicrosoftEmailRecord.Participant> participants, string role, JsonElement message, string arrayPropertyName)
    {
        if (!message.TryGetProperty(arrayPropertyName, out var array))
        {
            return;
        }

        int ordinal = 0;
        foreach (var item in array.EnumerateArray())
        {
            GetEmailAddressFromItem(item, out string? name, out string? address);
            participants.Add(new MicrosoftEmailRecord.Participant(role, name, address, ordinal++));
        }
    }

    private static string CreateCalendarAttendeesJson(JsonElement calendarEvent)
    {
        var attendees = new List<MicrosoftEventRecord.Attendee>();
        if (calendarEvent.TryGetProperty("attendees", out var array))
        {
            int ordinal = 0;
            foreach (var attendee in array.EnumerateArray())
            {
                GetEmailAddressFromItem(attendee, out string? name, out string? address);
                string? response = null;
                if (attendee.TryGetProperty("status", out var status))
                {
                    response = Str(status, "response");
                }

                attendees.Add(new MicrosoftEventRecord.Attendee(Str(attendee, "type"), name, address, response, ordinal++));
            }
        }

        return JsonSerializer.Serialize(attendees);
    }

    private static string? ExtractPlainText(string? contentType, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        string text = string.Equals(contentType, "html", StringComparison.OrdinalIgnoreCase)
            ? ExtractFromHtml(content)
            : content;

        text = WebUtility.HtmlDecode(text);
        text = CollapseWhitespaceRegex.Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string ExtractFromHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var removableNodes = document.DocumentNode.SelectNodes("//script|//style|//noscript");
        if (removableNodes is null)
        {
            return document.DocumentNode.InnerText;
        }

        foreach (var node in removableNodes)
        {
            node.Remove();
        }

        return document.DocumentNode.InnerText;
    }
}
