using System.Globalization;
using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Imports downloaded Microsoft and LinkedIn export data into the raw Evelyn SQLite database and rebuilds the search indexes afterwards.
/// </summary>
public sealed class ImportOrchestrator(IEvelynRawRepository db, string exportRoot, string? microsoftUserId = null, string? linkedInUserId = null)
{
    private static readonly JsonDocumentOptions JsonOpts = new() { AllowTrailingCommas = true };

    /// <summary>
    /// Imports Microsoft data first, then LinkedIn data, rebuilds full-text indexes, and prints a final raw-table summary.
    /// </summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        await using var conn = db.OpenConnection();
        await ExecAsync(conn, "PRAGMA foreign_keys = ON;", ct);

        Console.WriteLine("Microsoft:");
        await ImportMicrosoftCoreAsync(conn, ct);

        Console.WriteLine("\nLinkedIn:");
        await ImportLinkedInCoreAsync(conn, ct);

        Console.WriteLine("\nRebuilding full-text search indexes...");
        await RebuildFtsAsync(conn, ct);

        Console.WriteLine();
        await PrintSummaryAsync(conn, ct);
    }

    /// <summary>
    /// Imports only Microsoft export data, rebuilds full-text indexes, and prints a final raw-table summary.
    /// </summary>
    public async Task RunMicrosoftAsync(CancellationToken ct = default)
    {
        await using var conn = db.OpenConnection();
        await ExecAsync(conn, "PRAGMA foreign_keys = ON;", ct);

        Console.WriteLine("Microsoft:");
        await ImportMicrosoftCoreAsync(conn, ct);

        Console.WriteLine("\nRebuilding full-text search indexes...");
        await RebuildFtsAsync(conn, ct);

        Console.WriteLine();
        await PrintSummaryAsync(conn, ct);
    }

    /// <summary>
    /// Imports one Microsoft export resource, rebuilds full-text indexes, and prints a final raw-table summary.
    /// </summary>
    public async Task RunMicrosoftAsync(MicrosoftDownloadResource resource, string? runName = null, CancellationToken ct = default)
    {
        await using var conn = db.OpenConnection();
        await ExecAsync(conn, "PRAGMA foreign_keys = ON;", ct);

        Console.WriteLine("Microsoft:");
        await ImportMicrosoftCoreAsync(conn, ct, resource, runName);

        Console.WriteLine("\nRebuilding full-text search indexes...");
        await RebuildFtsAsync(conn, ct);

        Console.WriteLine();
        await PrintSummaryAsync(conn, ct);
    }

    /// <summary>
    /// Imports only LinkedIn export data, rebuilds full-text indexes, and prints a final raw-table summary.
    /// </summary>
    public async Task RunLinkedInAsync(CancellationToken ct = default)
    {
        await using var conn = db.OpenConnection();
        await ExecAsync(conn, "PRAGMA foreign_keys = ON;", ct);

        Console.WriteLine("LinkedIn:");
        await ImportLinkedInCoreAsync(conn, ct);

        Console.WriteLine("\nRebuilding full-text search indexes...");
        await RebuildFtsAsync(conn, ct);

        Console.WriteLine();
        await PrintSummaryAsync(conn, ct);
    }

    /// <summary>
    /// Imports one LinkedIn export resource, rebuilds full-text indexes, and prints a final raw-table summary.
    /// </summary>
    public async Task RunLinkedInAsync(LinkedInDownloadResource resource, string? runName = null, CancellationToken ct = default)
    {
        await using var conn = db.OpenConnection();
        await ExecAsync(conn, "PRAGMA foreign_keys = ON;", ct);

        Console.WriteLine("LinkedIn:");
        await ImportLinkedInCoreAsync(conn, ct, resource, runName);

        Console.WriteLine("\nRebuilding full-text search indexes...");
        await RebuildFtsAsync(conn, ct);

        Console.WriteLine();
        await PrintSummaryAsync(conn, ct);
    }

    // ─── Top-level dispatchers ──────────────────────────────────────────────────

    private async Task ImportMicrosoftCoreAsync(SqliteConnection conn, CancellationToken ct, MicrosoftDownloadResource? resource = null, string? runName = null)
    {
        string root = Path.Combine(exportRoot, "Microsoft");
        string? accountDir = SelectAccountDirectory(root, microsoftUserId);
        if (accountDir is null)
        {
            return;
        }

        // Replace contacts once up front so reruns remove deleted contacts before page imports refill the table.
        if ((resource is null || resource == MicrosoftDownloadResource.Contacts) &&
            Directory.Exists(Path.Combine(accountDir, "contacts")))
        {
            await ReplaceContactsAsync(conn, ct);
        }

        string account = Path.GetFileName(accountDir);
        if (resource is null || resource == MicrosoftDownloadResource.Email)
        {
            await ImportRunAsync(conn, "Microsoft", account, accountDir, "email", ImportEmailPageAsync, runName, ct);
        }

        if (resource is null || resource == MicrosoftDownloadResource.Calendar)
        {
            await ImportRunAsync(conn, "Microsoft", account, accountDir, "calendar", ImportCalendarPageAsync, runName, ct);
        }

        if (resource is null || resource == MicrosoftDownloadResource.Contacts)
        {
            await ImportRunAsync(conn, "Microsoft", account, accountDir, "contacts", ImportContactsPageAsync, runName, ct);
        }
    }

    private async Task ImportLinkedInCoreAsync(SqliteConnection conn, CancellationToken ct, LinkedInDownloadResource? resource = null, string? runName = null)
    {
        string? accountDir = SelectAccountDirectory([Path.Combine(exportRoot, "LinkedIn"), exportRoot], linkedInUserId);
        if (accountDir is null)
        {
            return;
        }

        string account = Path.GetFileName(accountDir);
        if (resource is null || resource == LinkedInDownloadResource.Connections)
        {
            await ImportRunAsync(conn, "LinkedIn", account, accountDir, "connections", ImportConnectionsPageAsync, runName, ct);
        }

        if (resource is null || resource == LinkedInDownloadResource.Inbox)
        {
            await ImportRunAsync(conn, "LinkedIn", account, accountDir, "inbox", ImportInboxPageAsync, runName, ct);
        }
    }

    private static string? SelectAccountDirectory(string[] roots, string? userId)
    {
        foreach (string root in roots)
        {
            string? accountDir = SelectAccountDirectory(root, userId);
            if (accountDir is not null)
            {
                return accountDir;
            }
        }

        return null;
    }

    private static string? SelectAccountDirectory(string root, string? userId)
    {
        if (!Directory.Exists(root))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidOperationException($"Missing configured account folder for export root '{root}'.");
        }

        string accountDir = Path.Combine(root, ImportPaths.SanitizePathSegment(userId));
        if (!Directory.Exists(accountDir))
        {
            throw new InvalidOperationException($"Export folder not found for configured account '{userId}': {accountDir}");
        }

        return accountDir;
    }

    private static async Task ImportRunAsync(
        SqliteConnection conn,
        string sourceSystem,
        string account,
        string accountDir,
        string resourceType,
        Func<SqliteConnection, string, JsonElement, CancellationToken, Task<int>> pageImporter,
        string? runName,
        CancellationToken ct)
    {
        string resourceDir = Path.Combine(accountDir, resourceType);
        if (!Directory.Exists(resourceDir))
        {
            return;
        }

        string? runDir = SelectRunDirectory(resourceDir, runName);
        if (runDir is null)
        {
            return;
        }

        int total = 0;
        string runFolderName = Path.GetFileName(runDir);
        Console.Write($"  {account}/{resourceType}/{runFolderName} ... ");

        foreach (string? pageFile in Directory.GetFiles(runDir, "page-*.json").OrderBy(f => f))
        {
            string json = await File.ReadAllTextAsync(pageFile, ct);
            using var doc = JsonDocument.Parse(json, JsonOpts);
            await using var tx = await conn.BeginTransactionAsync(ct);
            total += await pageImporter(conn, runDir, doc.RootElement, ct);
            await tx.CommitAsync(ct);
        }

        await UpsertImportRunAsync(conn, sourceSystem, account, resourceType, runDir, ct);
        Console.WriteLine($"{total:N0}");
    }

    private static string? SelectRunDirectory(string resourceDir, string? runName)
    {
        string[] runDirs = Directory.GetDirectories(resourceDir);
        if (runDirs.Length == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(runName))
        {
            if (Path.IsPathRooted(runName))
            {
                throw new InvalidOperationException($"Run folder name must be relative: {runName}");
            }

            string requestedRunDir = Path.Combine(resourceDir, runName);
            if (!Directory.Exists(requestedRunDir))
            {
                throw new InvalidOperationException($"Run folder not found: {requestedRunDir}");
            }

            return requestedRunDir;
        }

        return runDirs.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).Last();
    }

    // ─── Email ─────────────────────────────────────────────────────────────────

    private static async Task<int> ImportEmailPageAsync(SqliteConnection conn, string runFolder, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        using var msgCmd = conn.CreateCommand();
        msgCmd.CommandText = """
            INSERT OR REPLACE INTO EmailMessage (
                MessageId, ConversationId, InternetMessageId, Subject,
                BodyPreview, BodyContentType, BodyContent, BodyText,
                FromName, FromAddress, SenderName, SenderAddress, SentAtUtc, ReceivedAtUtc, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, ParentFolderId, HasAttachments, IsRead, WebLink, ParticipantsJson, SourceRunFolder, RawJson
            )VALUES (
                $message_id, $conversation_id, $internet_message_id, $subject,
                $body_preview, $body_content_type, $body_content, $body_text,
                $from_name, $from_address, $sender_name, $sender_address,
                $sent_at_utc, $received_at_utc, $change_key, $created_at_utc, $last_modified_at_utc,
                $parent_folder_id, $has_attachments, $is_read, $web_link, $participants_json,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(msgCmd, "$message_id", "$conversation_id", "$internet_message_id", "$subject",
            "$body_preview", "$body_content_type", "$body_content", "$body_text",
            "$from_name", "$from_address", "$sender_name", "$sender_address",
            "$sent_at_utc", "$received_at_utc", "$change_key", "$created_at_utc", "$last_modified_at_utc",
            "$parent_folder_id", "$has_attachments", "$is_read", "$web_link", "$participants_json",
            "$source_run_folder", "$raw_json");

        int count = 0;
        // Upsert the message with its embedded participant JSON from the same payload page.
        foreach (var msg in values.EnumerateArray())
        {
            string? messageId = msg.Str("id");
            if (messageId is null)
            {
                continue;
            }

            GetEmailAddress(msg, "from", out string? fromName, out string? fromAddr);
            GetEmailAddress(msg, "sender", out string? senderName, out string? senderAddr);

            string? bodyContentType = null, bodyContent = null;
            if (msg.TryGetProperty("body", out var body))
            {
                bodyContentType = body.Str("contentType");
                bodyContent = body.Str("content");
            }
            string? bodyText = HtmlHelper.ExtractPlainText(bodyContentType, bodyContent);

            SetParams(msgCmd,
                "$message_id", messageId,
                "$conversation_id", msg.Str("conversationId"),
                "$internet_message_id", msg.Str("internetMessageId"),
                "$subject", msg.Str("subject"),
                "$body_preview", msg.Str("bodyPreview"),
                "$body_content_type", bodyContentType,
                "$body_content", bodyContent,
                "$body_text", bodyText,
                "$from_name", fromName,
                "$from_address", fromAddr,
                "$sender_name", senderName,
                "$sender_address", senderAddr,
                "$sent_at_utc", msg.Str("sentDateTime"),
                "$received_at_utc", msg.Str("receivedDateTime"),
                "$change_key", msg.Str("changeKey"),
                "$created_at_utc", msg.Str("createdDateTime"),
                "$last_modified_at_utc", msg.Str("lastModifiedDateTime"),
                "$parent_folder_id", msg.Str("parentFolderId"),
                "$has_attachments", Bool(msg, "hasAttachments"),
                "$is_read", Bool(msg, "isRead"),
                "$web_link", msg.Str("webLink"),
                "$participants_json", CreateEmailParticipantsJson(msg),
                "$source_run_folder", runFolder,
                "$raw_json", msg.GetRawText());
            await msgCmd.ExecuteNonQueryAsync(ct);

            count++;
        }

        return count;
    }

    // ─── Calendar ──────────────────────────────────────────────────────────────

    private static async Task<int> ImportCalendarPageAsync(SqliteConnection conn, string runFolder, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        using var evCmd = conn.CreateCommand();
        evCmd.CommandText = """
            INSERT OR REPLACE INTO CalendarEvent (
                EventId, IcalUid, SeriesMasterId, Type, Subject, BodyPreview, BodyContentType, BodyContent, BodyText,
                OrganizerName, OrganizerAddress, StartAtUtc, EndAtUtc, StartTimezone, EndTimezone, IsAllDay,
                IsCancelled, ShowAs, LocationDisplayName, WebLink, CategoriesJson, ChangeKey, CreatedAtUtc,
                LastModifiedAtUtc, AttendeesJson, SourceRunFolder, RawJson) VALUES (
                $event_id, $ical_uid, $series_master_id, $type,
                $subject, $body_preview, $body_content_type, $body_content, $body_text,
                $organizer_name, $organizer_address,
                $start_at_utc, $end_at_utc, $start_timezone, $end_timezone,
                $is_all_day, $is_cancelled, $show_as,
                $location_display_name, $web_link, $categories_json,
                $change_key, $created_at_utc, $last_modified_at_utc, $attendees_json,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(evCmd,
            "$event_id", "$ical_uid", "$series_master_id", "$type",
            "$subject", "$body_preview", "$body_content_type", "$body_content", "$body_text",
            "$organizer_name", "$organizer_address",
            "$start_at_utc", "$end_at_utc", "$start_timezone", "$end_timezone",
            "$is_all_day", "$is_cancelled", "$show_as",
            "$location_display_name", "$web_link", "$categories_json",
            "$change_key", "$created_at_utc", "$last_modified_at_utc", "$attendees_json",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var ev in values.EnumerateArray())
        {
            string? eventId = ev.Str("id");
            if (eventId is null)
            {
                continue;
            }

            GetEmailAddress(ev, "organizer", out string? orgName, out string? orgAddr);

            string? startAt = null, startTz = null, endAt = null, endTz = null;
            if (ev.TryGetProperty("start", out var start))
            {
                startAt = start.Str("dateTime");
                startTz = start.Str("timeZone");
            }
            if (ev.TryGetProperty("end", out var end))
            {
                endAt = end.Str("dateTime");
                endTz = end.Str("timeZone");
            }

            string? locationName = null;
            if (ev.TryGetProperty("location", out var loc))
            {
                locationName = loc.Str("displayName");
            }

            string? bodyContentType = null, bodyContent = null;
            if (ev.TryGetProperty("body", out var body))
            {
                bodyContentType = body.Str("contentType");
                bodyContent = body.Str("content");
            }
            string? bodyText = HtmlHelper.ExtractPlainText(bodyContentType, bodyContent);

            string? categoriesJson = ev.TryGetProperty("categories", out var cats)
                ? cats.GetRawText()
                : null;

            SetParams(evCmd,
                "$event_id", eventId,
                "$ical_uid", ev.Str("iCalUId"),
                "$series_master_id", ev.Str("seriesMasterId"),
                "$type", ev.Str("type"),
                "$subject", ev.Str("subject"),
                "$body_preview", ev.Str("bodyPreview"),
                "$body_content_type", bodyContentType,
                "$body_content", bodyContent,
                "$body_text", bodyText,
                "$organizer_name", orgName,
                "$organizer_address", orgAddr,
                "$start_at_utc", startAt,
                "$end_at_utc", endAt,
                "$start_timezone", startTz,
                "$end_timezone", endTz,
                "$is_all_day", Bool(ev, "isAllDay"),
                "$is_cancelled", Bool(ev, "isCancelled"),
                "$show_as", ev.Str("showAs"),
                "$location_display_name", locationName,
                "$web_link", ev.Str("webLink"),
                "$categories_json", categoriesJson,
                "$change_key", ev.Str("changeKey"),
                "$created_at_utc", ev.Str("createdDateTime"),
                "$last_modified_at_utc", ev.Str("lastModifiedDateTime"),
                "$attendees_json", CreateCalendarAttendeesJson(ev),
                "$source_run_folder", runFolder,
                "$raw_json", ev.GetRawText());
            await evCmd.ExecuteNonQueryAsync(ct);

            count++;
        }

        return count;
    }

    // ─── Contacts ──────────────────────────────────────────────────────────────

    private static async Task<int> ImportContactsPageAsync(SqliteConnection conn, string runFolder, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("value", out var values))
        {
            return 0;
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO Contact (
                ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone,
                BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ParentFolderId, ChangeKey,
                CreatedAtUtc, LastModifiedAtUtc, SourceRunFolder, RawJson) VALUES (
                $contact_id, $display_name, $given_name, $surname,
                $company_name, $job_title, $personal_notes, $mobile_phone,
                $business_phones_json, $home_phones_json, $email_addresses_json,
                $categories_json, $parent_folder_id, $change_key,
                $created_at_utc, $last_modified_at_utc,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(cmd,
            "$contact_id", "$display_name", "$given_name", "$surname",
            "$company_name", "$job_title", "$personal_notes", "$mobile_phone",
            "$business_phones_json", "$home_phones_json", "$email_addresses_json",
            "$categories_json", "$parent_folder_id", "$change_key",
            "$created_at_utc", "$last_modified_at_utc",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var c in values.EnumerateArray())
        {
            string? contactId = c.Str("id");
            if (contactId is null)
            {
                continue;
            }

            SetParams(cmd,
                "$contact_id", contactId,
                "$display_name", c.Str("displayName"),
                "$given_name", c.Str("givenName"),
                "$surname", c.Str("surname"),
                "$company_name", c.Str("companyName"),
                "$job_title", c.Str("jobTitle"),
                "$personal_notes", c.Str("personalNotes"),
                "$mobile_phone", c.Str("mobilePhone"),
                "$business_phones_json", RawOrNull(c, "businessPhones"),
                "$home_phones_json", RawOrNull(c, "homePhones"),
                "$email_addresses_json", RawOrNull(c, "emailAddresses"),
                "$categories_json", RawOrNull(c, "categories"),
                "$parent_folder_id", c.Str("parentFolderId"),
                "$change_key", c.Str("changeKey"),
                "$created_at_utc", c.Str("createdDateTime"),
                "$last_modified_at_utc", c.Str("lastModifiedDateTime"),
                "$source_run_folder", runFolder,
                "$raw_json", c.GetRawText());
            await cmd.ExecuteNonQueryAsync(ct);
            count++;
        }

        return count;
    }

    private static async Task ReplaceContactsAsync(SqliteConnection conn, CancellationToken ct)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Contact;";
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ─── LinkedIn connections ───────────────────────────────────────────────────

    private static async Task<int> ImportConnectionsPageAsync(SqliteConnection conn, string runFolder, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO LinkedInConnection (
                ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn, EmailAddress,
                SourceRunFolder, RawJson) VALUES (
                $profile_url, $first_name, $last_name, $full_name,
                $company, $position, $connected_on, $email_address,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(cmd,
            "$profile_url", "$first_name", "$last_name", "$full_name",
            "$company", "$position", "$connected_on", "$email_address",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var el in elements.EnumerateArray())
        {
            if (!el.TryGetProperty("snapshotData", out var snapArr))
            {
                continue;
            }

            foreach (var snap in snapArr.EnumerateArray())
            {
                string? url = snap.Str("URL");
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                string? firstName = snap.Str("First Name");
                string? lastName = snap.Str("Last Name");
                string? connectedOnRaw = snap.Str("Connected On");
                string? connectedOn = ParseLinkedInDate(connectedOnRaw);

                SetParams(cmd,
                    "$profile_url", url,
                    "$first_name", firstName,
                    "$last_name", lastName,
                    "$full_name", string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName)
                        ? null
                        : $"{firstName} {lastName}".Trim(),
                    "$company", snap.Str("Company"),
                    "$position", snap.Str("Position"),
                    "$connected_on", connectedOn,
                    "$email_address", snap.Str("Email Address"),
                    "$source_run_folder", runFolder,
                    "$raw_json", snap.GetRawText());
                await cmd.ExecuteNonQueryAsync(ct);
                count++;
            }
        }

        return count;
    }

    // ─── LinkedIn inbox ─────────────────────────────────────────────────────────

    private static async Task<int> ImportInboxPageAsync(SqliteConnection conn, string runFolder, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("elements", out var elements))
        {
            return 0;
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO LinkedInMessage (
                ConversationId, SentAtUtc, Subject, ConversationTitle, Folder, FromName, ToName,
                SenderProfileUrl, RecipientProfileUrlsJson, AttachmentsJson, Content, SourceRunFolder, RawJson
            )VALUES (
                $conversation_id, $sent_at_utc, $subject, $conversation_title, $folder,
                $from_name, $to_name, $sender_profile_url,
                $recipient_profile_urls_json, $attachments_json, $content,
                $source_run_folder, $raw_json
            )
            """;
        AddParams(cmd,
            "$conversation_id", "$sent_at_utc", "$subject", "$conversation_title", "$folder",
            "$from_name", "$to_name", "$sender_profile_url",
            "$recipient_profile_urls_json", "$attachments_json", "$content",
            "$source_run_folder", "$raw_json");

        int count = 0;
        foreach (var el in elements.EnumerateArray())
        {
            if (!el.TryGetProperty("snapshotData", out var snapArr))
            {
                continue;
            }

            foreach (var snap in snapArr.EnumerateArray())
            {
                string? convId = snap.Str("CONVERSATION ID");
                if (string.IsNullOrWhiteSpace(convId))
                {
                    continue;
                }

                string? dateRaw = snap.Str("DATE");
                string? sentAt = ParseLinkedInMessageDate(dateRaw);

                // Recipient profile URLs may be semicolon-separated; store as JSON array
                string? recipUrlsRaw = snap.Str("RECIPIENT PROFILE URLS");
                string recipUrlsJson = SerializeStringListToJson(recipUrlsRaw);

                // Attachments - comma-separated; store as JSON array
                string? attachmentsRaw = snap.Str("ATTACHMENTS");
                string attachmentsJson = SerializeStringListToJson(attachmentsRaw);

                SetParams(cmd,
                    "$conversation_id", convId,
                    "$sent_at_utc", sentAt ?? dateRaw,
                    "$subject", snap.Str("SUBJECT"),
                    "$conversation_title", snap.Str("CONVERSATION TITLE"),
                    "$folder", snap.Str("FOLDER"),
                    "$from_name", snap.Str("FROM"),
                    "$to_name", snap.Str("TO"),
                    "$sender_profile_url", snap.Str("SENDER PROFILE URL"),
                    "$recipient_profile_urls_json", recipUrlsJson,
                    "$attachments_json", attachmentsJson,
                    "$content", snap.Str("CONTENT"),
                    "$source_run_folder", runFolder,
                    "$raw_json", snap.GetRawText());
                await cmd.ExecuteNonQueryAsync(ct);
                count++;
            }
        }

        return count;
    }

    // ─── FTS & summary ─────────────────────────────────────────────────────────

    private static async Task RebuildFtsAsync(SqliteConnection conn, CancellationToken ct)
    {
        await ExecAsync(conn, "INSERT INTO FtsEmailSearch(FtsEmailSearch) VALUES('rebuild');", ct);
        Console.Write("  email_search ... done. ");
        await ExecAsync(conn, "INSERT INTO FtsCalendarSearch(FtsCalendarSearch) VALUES('rebuild');", ct);
        Console.WriteLine("calendar_search ... done.");
    }

    private static async Task PrintSummaryAsync(SqliteConnection conn, CancellationToken ct)
    {
        Console.WriteLine("Row counts:");
        foreach (string? table in new[] {
            "EmailMessage",
            "CalendarEvent",
            "Contact",
            "LinkedInConnection", "LinkedInMessage",
            "ImportRun" })
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
            long count = (long)(await cmd.ExecuteScalarAsync(ct))!;
            Console.WriteLine($"  {table,-30} {count,8:N0}");
        }
    }

    private static async Task UpsertImportRunAsync(
        SqliteConnection conn,
        string sourceSystem,
        string account,
        string resourceType,
        string runFolder,
        CancellationToken ct)
    {
        string runId = $"{sourceSystem}/{account}/{resourceType}/{Path.GetFileName(runFolder)}";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO ImportRun (RunId, SourceSystem, ResourceType, RunFolder, Status)
            VALUES ($run_id, $source_system, $resource_type, $run_folder, 'completed')
            """;
        cmd.Parameters.AddWithValue("$run_id", runId);
        cmd.Parameters.AddWithValue("$source_system", sourceSystem);
        cmd.Parameters.AddWithValue("$resource_type", resourceType);
        cmd.Parameters.AddWithValue("$run_folder", runFolder);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ─── Helpers ───────────────────────────────────────────────────────────────

    private static Task ExecAsync(SqliteConnection conn, string sql, CancellationToken ct)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteNonQueryAsync(ct);
    }

    private static void AddParams(SqliteCommand cmd, params string[] names)
    {
        foreach (string name in names)
        {
            cmd.Parameters.Add(name, SqliteType.Text);
        }
    }

    /// <summary>
    /// Sets parameter values by alternating name/value pairs.
    /// Null values are mapped to DBNull.Value.
    /// </summary>
    private static void SetParams(SqliteCommand cmd, params object?[] pairs)
    {
        for (int i = 0; i < pairs.Length - 1; i += 2)
        {
            string name = (string)pairs[i]!;
            object? value = pairs[i + 1];
            cmd.Parameters[name].Value = value ?? DBNull.Value;
        }
    }

    private static int Bool(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True ? 1 : 0;

    private static string? RawOrNull(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) ? v.GetRawText() : null;

    /// <summary>
    /// Extracts name and address from a Graph API recipient object:
    /// <c>{ "emailAddress": { "name": ..., "address": ... } }</c>.
    /// </summary>
    private static void GetEmailAddress(JsonElement parent, string prop, out string? name, out string? address)
    {
        name = null;
        address = null;
        if (!parent.TryGetProperty(prop, out var holder))
        {
            return;
        }

        if (!holder.TryGetProperty("emailAddress", out var ea))
        {
            return;
        }

        name = ea.Str("name");
        address = ea.Str("address");
    }

    /// <summary>
    /// Extracts the display name and address from a direct recipient item.
    /// </summary>
    private static void GetEmailAddressFromItem(JsonElement item, out string? name, out string? address)
    {
        name = null;
        address = null;
        if (!item.TryGetProperty("emailAddress", out var ea))
        {
            return;
        }

        name = ea.Str("name");
        address = ea.Str("address");
    }

    // LinkedIn "Connected On" format: "20 May 2026"
    private static string? ParseLinkedInDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return DateTime.TryParseExact(raw.Trim(), "dd MMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : raw;
    }

    // LinkedIn message "DATE" format: "2018-06-14 12:35:41 UTC"
    private static string? ParseLinkedInMessageDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string normalized = raw.Trim().Replace(" UTC", "Z").Replace(' ', 'T');
        return DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt)
            ? dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            : raw;
    }

    private static string SerializeStringListToJson(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "[]";
        }

        string[] parts = raw.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return "[" + string.Join(",", parts.Select(p => JsonSerializer.Serialize(p))) + "]";
    }

    private static string CreateEmailParticipantsJson(JsonElement message)
    {
        var participants = new List<EmailMessageRecord.Participant>();
        AddSingleEmailParticipant(participants, "From", message, "from", 0);
        AddSingleEmailParticipant(participants, "Sender", message, "sender", 0);
        AddEmailRecipientArray(participants, "To", message, "toRecipients");
        AddEmailRecipientArray(participants, "Cc", message, "ccRecipients");
        AddEmailRecipientArray(participants, "Bcc", message, "bccRecipients");
        return JsonSerializer.Serialize(participants);
    }

    private static void AddSingleEmailParticipant(
        List<EmailMessageRecord.Participant> participants,
        string role,
        JsonElement message,
        string propertyName,
        int ordinal)
    {
        GetEmailAddress(message, propertyName, out string? name, out string? address);
        if (name is null && address is null)
        {
            return;
        }

        participants.Add(new EmailMessageRecord.Participant(role, name, address, ordinal));
    }

    private static void AddEmailRecipientArray(List<EmailMessageRecord.Participant> participants, string role, JsonElement message, string arrayPropertyName)
    {
        if (!message.TryGetProperty(arrayPropertyName, out var array))
        {
            return;
        }

        int ordinal = 0;
        foreach (var item in array.EnumerateArray())
        {
            GetEmailAddressFromItem(item, out string? name, out string? address);
            participants.Add(new EmailMessageRecord.Participant(role, name, address, ordinal++));
        }
    }

    private static string CreateCalendarAttendeesJson(JsonElement calendarEvent)
    {
        var attendees = new List<CalendarEventRecord.Attendee>();
        if (calendarEvent.TryGetProperty("attendees", out var array))
        {
            int ordinal = 0;
            foreach (var attendee in array.EnumerateArray())
            {
                GetEmailAddressFromItem(attendee, out string? name, out string? address);
                string? response = null, responseTime = null;
                if (attendee.TryGetProperty("status", out var status))
                {
                    response = status.Str("response");
                    responseTime = status.Str("time");
                }

                attendees.Add(new CalendarEventRecord.Attendee(attendee.Str("type"), name, address, response, responseTime, ordinal++));
            }
        }

        return JsonSerializer.Serialize(attendees);
    }
}
