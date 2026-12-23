using System.Data;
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
public sealed class SqliteEvelynRawRepositoryForImport(string databasePath) : SqliteRepository(databasePath), IEvelynRawRepositoryForImport
{
    private static readonly Regex CollapseWhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    /// <inheritdoc />
    public async Task<RunRecord> CreateRunAsync(string type, string detailsJson, CancellationToken cancellationToken = default) =>
        (await CreateRunAsync(type, (_, _) => detailsJson, cancellationToken)).Run;

    /// <inheritdoc />
    public async Task<(RunRecord Run, int InterruptedCount)> CreateRunAsync(string type, Func<RunRecord?, RunRecord?, string> prepare,
        CancellationToken cancellationToken = default)
    {
        // Acquire the writer before reading progress so the previous worker cannot commit another page during the handoff.
        await using var command = CreateCommand();
        using var transaction = command.Transaction is null ? command.Connection!.BeginTransaction(deferred: false) : null;
        command.Transaction ??= transaction;
        command.Parameters.AddWithValue("$type", type);

        // Use insertion order for attempts: interrupting an older run changes its update time. Baselines follow completion order.
        command.CommandText = """
            SELECT Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run WHERE Operation = 'Import' AND Type = $type ORDER BY rowid DESC LIMIT 1;
            SELECT Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run WHERE Operation = 'Import' AND Type = $type AND State = 'Completed'
            ORDER BY UpdatedAtUtc DESC, rowid DESC LIMIT 1;
            """;
        string detailsJson;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            var last = await reader.ReadAsync(cancellationToken) ? RunRecord.Read(reader) : null;
            await reader.NextResultAsync(cancellationToken);
            var completed = await reader.ReadAsync(cancellationToken) ? RunRecord.Read(reader) : null;
            detailsJson = prepare(last, completed);
        }

        var now = DateTime.UtcNow;
        var run = new RunRecord(Guid.NewGuid(), "Import", type, "Running", detailsJson, null, now, now);

        command.CommandText = """
            UPDATE Run SET State = 'Interrupted', UpdatedAtUtc = $now
            WHERE Operation = 'Import' AND Type = $type AND State = 'Running';
            """;
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        int interruptedCount = await command.ExecuteNonQueryAsync(cancellationToken);

        command.CommandText = """
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ($id, 'Import', $type, 'Running', $details, $now, $now);
            """;
        command.Parameters.AddWithValue("$id", run.Id.ToString("D"));
        command.Parameters.AddWithValue("$details", detailsJson);
        await command.ExecuteNonQueryAsync(cancellationToken);
        transaction?.Commit();

        return (run, interruptedCount);
    }

    /// <inheritdoc />
    public async Task<RunRecord?> LoadRunAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(
            """
            SELECT Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Operation = 'Import' AND Id = $id
            """,
            ("$id", runId.ToString("D", CultureInfo.InvariantCulture)));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? RunRecord.Read(reader) : null;
    }

    /// <inheritdoc />
    public async Task<RunRecord?> LoadLatestRunAsync(string type, IReadOnlyList<string> states, CancellationToken cancellationToken = default)
    {
        if (states.Count == 0)
        {
            return null;
        }

        // Build a simple OR predicate instead of dynamic SQL concatenation so the latest matching run stays parameterized.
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
            $"""
            SELECT Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Operation = 'Import' AND Type = $type
              AND ({statePredicate})
            ORDER BY UpdatedAtUtc DESC, rowid DESC
            LIMIT 1
            """,
            parameters.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? RunRecord.Read(reader) : null;
    }

    /// <inheritdoc />
    public async Task UpdateRunAsync(Guid runId, string state, string detailsJson, string? lastErrorResponseJson,
        CancellationToken cancellationToken = default)
    {
        // Keep the run row as the single source of truth for checkpoint, state, and last failure details.
        await using var command = CreateCommand(
            """
            UPDATE Run
            SET State = $state,
                DetailsJson = $details_json,
                LastErrorResponseJson = $last_error_response_json,
                UpdatedAtUtc = $updated_at_utc
            WHERE Operation = 'Import' AND Id = $id AND State = 'Running'
            """,
            ("$id", runId.ToString("D", CultureInfo.InvariantCulture)),
            ("$state", state),
            ("$details_json", detailsJson),
            ("$last_error_response_json", lastErrorResponseJson),
            ("$updated_at_utc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            // Another import may have taken over while this worker was downloading the page.
            throw new DBConcurrencyException($"Import run {runId} is no longer running. Concurrent imports of the same resource are not supported.");
        }
    }

    /// <inheritdoc />
    public Task<int> ImportMicrosoftPageAsync(string runReference, string resource, JsonElement root, CancellationToken cancellationToken = default) =>
        resource switch
        {
            "email" => ImportMicrosoftEmailPageAsync(runReference, root, cancellationToken),
            "calendar" => ImportMicrosoftEventPageAsync(runReference, root, cancellationToken),
            _ => ImportMicrosoftContactPageAsync(runReference, root, cancellationToken),
        };

    /// <inheritdoc />
    public Task<int> ImportLinkedInPageAsync(string runReference, string resource, JsonElement root, CancellationToken cancellationToken = default) =>
        resource switch
        {
            "inbox" => ImportLinkedInMessagePageAsync(runReference, root, cancellationToken),
            _ => ImportLinkedInConnectionPageAsync(runReference, root, cancellationToken),
        };

    private async Task<int> ImportMicrosoftEmailPageAsync(string runReference, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        // Reuse one prepared command for the whole page so each message becomes one deterministic upsert.
        await using var command = CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftEmail (
                MessageId, ConversationId, InternetMessageId, Subject,
                BodyPreview,
                FromName, FromAddress, SenderName, SenderAddress, SentAtUtc, ReceivedAtUtc, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, ParticipantsJson, RunReference, RawJson
            )VALUES (
                $message_id, $conversation_id, $internet_message_id, $subject,
                $body_preview,
                $from_name, $from_address, $sender_name, $sender_address,
                $sent_at_utc, $received_at_utc, $change_key, $created_at_utc, $last_modified_at_utc,
                $participants_json, $run_reference, $raw_json
            )
            """;
        AddParams(command, "$message_id", "$conversation_id", "$internet_message_id", "$subject",
            "$body_preview",
            "$from_name", "$from_address", "$sender_name", "$sender_address",
            "$sent_at_utc", "$received_at_utc", "$change_key", "$created_at_utc", "$last_modified_at_utc",
            "$participants_json",
            "$run_reference", "$raw_json");

        int count = 0;
        foreach (var message in values.EnumerateArray())
        {
            // Skip malformed payload items early; only rows with a stable message id can be written idempotently.
            string? messageId = Str(message, "id");
            if (messageId is null)
            {
                continue;
            }

            // Pull the sender fields out once so the upsert can bind both provider names and addresses consistently.
            GetEmailAddress(message, "from", out string? fromName, out string? fromAddress);
            GetEmailAddress(message, "sender", out string? senderName, out string? senderAddress);

            // Rebind the per-row values and persist the raw page item as a single import record.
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
                "$run_reference", runReference,
                "$raw_json", message.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private async Task<int> ImportMicrosoftEventPageAsync(string runReference, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        // Reuse one command for the entire page so every calendar item shares the same insert shape.
        await using var command = CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftEvent (
                EventId, IcalUid, SeriesMasterId, Type, Subject, BodyPreview,
                BodyContentType, BodyContent, BodyText,
                OrganizerName, OrganizerAddress, StartAtUtc, EndAtUtc, StartTimezone, EndTimezone, IsAllDay,
                IsCancelled, IsOrganizer, ShowAs, LocationDisplayName, CategoriesJson, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, AttendeesJson, RunReference, RawJson) VALUES (
                $event_id, $ical_uid, $series_master_id, $type,
                $subject, $body_preview,
                $body_content_type, $body_content, $body_text,
                $organizer_name, $organizer_address,
                $start_at_utc, $end_at_utc, $start_timezone, $end_timezone,
                $is_all_day, $is_cancelled, $is_organizer, $show_as,
                $location_display_name, $categories_json,
                $change_key, $created_at_utc, $last_modified_at_utc, $attendees_json,
                $run_reference, $raw_json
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
            "$run_reference", "$raw_json");

        int count = 0;
        foreach (var calendarEvent in values.EnumerateArray())
        {
            // Skip items without a stable event id because the raw table is keyed by that source identity.
            string? eventId = Str(calendarEvent, "id");
            if (eventId is null)
            {
                continue;
            }

            // Normalize organizer and time-window fields up front so the later bind step stays straightforward.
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

            // Bind the row-specific values and persist the full raw event payload alongside the normalized columns.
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
                "$run_reference", runReference,
                "$raw_json", calendarEvent.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private async Task<int> ImportMicrosoftContactPageAsync(string runReference, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        // Reuse a single prepared statement for the whole contact page so the upsert shape stays stable.
        await using var command = CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO MicrosoftContact (
                ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone,
                BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey,
                CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson) VALUES (
                $contact_id, $display_name, $given_name, $surname,
                $company_name, $job_title, $personal_notes, $mobile_phone,
                $business_phones_json, $home_phones_json, $email_addresses_json,
                $categories_json, $change_key,
                $created_at_utc, $last_modified_at_utc,
                $run_reference, $raw_json
            )
            """;
        AddParams(command,
            "$contact_id", "$display_name", "$given_name", "$surname",
            "$company_name", "$job_title", "$personal_notes", "$mobile_phone",
            "$business_phones_json", "$home_phones_json", "$email_addresses_json",
            "$categories_json", "$change_key",
            "$created_at_utc", "$last_modified_at_utc",
            "$run_reference", "$raw_json");

        int count = 0;
        foreach (var contact in values.EnumerateArray())
        {
            // Skip malformed contacts that do not have a stable source key.
            string? contactId = Str(contact, "id");
            if (contactId is null)
            {
                continue;
            }

            // Bind the source fields and write the row as an idempotent replacement.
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
                "$run_reference", runReference,
                "$raw_json", contact.GetRawText());
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    private async Task<int> ImportLinkedInConnectionPageAsync(string runReference, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        // One prepared command is enough for the whole page because every snapshot shares the same insert shape.
        await using var command = CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO LinkedInConnection (
                ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn, EmailAddress,
                RunReference, RawJson) VALUES (
                $profile_url, $first_name, $last_name, $full_name,
                $company, $position, $connected_on, $email_address,
                $run_reference, $raw_json
            )
            """;
        AddParams(command,
            "$profile_url", "$first_name", "$last_name", "$full_name",
            "$company", "$position", "$connected_on", "$email_address",
            "$run_reference", "$raw_json");

        int count = 0;
        foreach (var element in elements.EnumerateArray())
        {
            // Some export elements do not carry profile snapshots, so skip those containers before iterating the actual rows.
            if (!element.TryGetProperty("snapshotData", out var snapshotArray))
            {
                continue;
            }

            foreach (var snapshot in snapshotArray.EnumerateArray())
            {
                // The profile URL is the durable key; if it is missing, the snapshot is not actionable.
                string? profileUrl = Str(snapshot, "URL");
                if (string.IsNullOrWhiteSpace(profileUrl))
                {
                    continue;
                }

                // Build the display name from the source fields so we keep the imported person shape intact.
                string? firstName = Str(snapshot, "First Name");
                string? lastName = Str(snapshot, "Last Name");
                string? connectedOn = ParseLinkedInDate(Str(snapshot, "Connected On"));

                // Rebind the row values and store both the normalized columns and the raw snapshot payload.
                SetParams(command,
                    "$profile_url", profileUrl,
                    "$first_name", firstName,
                    "$last_name", lastName,
                    "$full_name", string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName) ? null : $"{firstName} {lastName}".Trim(),
                    "$company", Str(snapshot, "Company"),
                    "$position", Str(snapshot, "Position"),
                    "$connected_on", connectedOn,
                    "$email_address", Str(snapshot, "Email Address"),
                    "$run_reference", runReference,
                    "$raw_json", snapshot.GetRawText());
                await command.ExecuteNonQueryAsync(cancellationToken);
                count++;
            }
        }

        return count;
    }

    private async Task<int> ImportLinkedInMessagePageAsync(string runReference, JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        // Reuse one prepared insert for the whole page; each snapshot just swaps out the row values.
        await using var command = CreateCommand();
        command.CommandText = """
            INSERT INTO LinkedInMessage (
                ConversationId, SentAtUtc, Subject, ConversationTitle, Folder, FromName, ToName,
                SenderProfileUrl, RecipientProfileUrlsJson, AttachmentsJson, Content, RunReference, RawJson
            )VALUES (
                $conversation_id, $sent_at_utc, $subject, $conversation_title, $folder,
                $from_name, $to_name, $sender_profile_url,
                $recipient_profile_urls_json, $attachments_json, $content,
                $run_reference, $raw_json
            )
            ON CONFLICT (ConversationId, SentAtUtc, SenderProfileUrl, FromName) DO UPDATE SET
                Subject = excluded.Subject,
                ConversationTitle = excluded.ConversationTitle,
                Folder = excluded.Folder,
                ToName = excluded.ToName,
                RecipientProfileUrlsJson = excluded.RecipientProfileUrlsJson,
                AttachmentsJson = excluded.AttachmentsJson,
                Content = excluded.Content,
                RunReference = excluded.RunReference,
                RawJson = excluded.RawJson
            """;
        AddParams(command,
            "$conversation_id", "$sent_at_utc", "$subject", "$conversation_title", "$folder",
            "$from_name", "$to_name", "$sender_profile_url",
            "$recipient_profile_urls_json", "$attachments_json", "$content",
            "$run_reference", "$raw_json");

        int count = 0;
        foreach (var element in elements.EnumerateArray())
        {
            // Ignore top-level containers that do not expose the actual snapshots.
            if (!element.TryGetProperty("snapshotData", out var snapshotArray))
            {
                continue;
            }

            foreach (var snapshot in snapshotArray.EnumerateArray())
            {
                // The conversation id is the durable grouping key for message rows.
                string? conversationId = Str(snapshot, "CONVERSATION ID");
                if (string.IsNullOrWhiteSpace(conversationId))
                {
                    continue;
                }

                // Normalize LinkedIn's date format when possible, but keep the raw date text as the fallback value.
                string? dateRaw = Str(snapshot, "DATE");
                string? sentAt = ParseLinkedInMessageDate(dateRaw);
                string recipientProfileUrlsJson = SerializeStringListToJson(Str(snapshot, "RECIPIENT PROFILE URLS"));
                string attachmentsJson = SerializeStringListToJson(Str(snapshot, "ATTACHMENTS"));

                // Bind the snapshot fields and persist the raw payload with the message row for later resume or review.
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
                    "$run_reference", runReference,
                    "$raw_json", snapshot.GetRawText());
                await command.ExecuteNonQueryAsync(cancellationToken);
                count++;
            }
        }

        return count;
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
