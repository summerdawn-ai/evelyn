using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Clean;

/// <summary>
/// Executes enrichment-specific batch operations against the clean Evelyn SQLite database.
/// </summary>
public sealed partial class SqliteEvelynCleanRepository
{
    /// <inheritdoc/>
    public async Task<RawEnrichmentSnapshot> LoadRawEnrichmentSnapshotAsync(
        string rawDatabasePath,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await AttachRawDatabaseAsync(connection, rawDatabasePath, cancellationToken);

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
            FROM raw.contacts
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
            FROM raw.linkedin_connections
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
            FROM raw.linkedin_messages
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
            FROM raw.email_messages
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
            FROM raw.email_participants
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
            FROM raw.calendar_events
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
            FROM raw.calendar_attendees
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

    /// <inheritdoc/>
    public async Task ReplaceDeterministicBuildAsync(
        DeterministicBuildResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        await using var connection = OpenConnection();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        string[] deleteStatements =
        [
            "DELETE FROM interaction_attributes;",
            "DELETE FROM interaction_contacts;",
            "DELETE FROM interactions;",
            "DELETE FROM contact_attributes;",
            "DELETE FROM contact_identities;",
            "DELETE FROM source_processing;",
            "DELETE FROM contacts;"
        ];

        foreach (string statement in deleteStatements)
        {
            await ExecuteNonQueryAsync(connection, transaction, statement, cancellationToken);
        }

        await InsertContactsAsync(connection, transaction, result.Contacts, cancellationToken);
        await InsertContactIdentitiesAsync(connection, transaction, result.ContactIdentities, cancellationToken);
        await InsertContactAttributesAsync(connection, transaction, result.ContactAttributes, cancellationToken);
        await InsertInteractionsAsync(connection, transaction, result.Interactions, cancellationToken);
        await InsertInteractionContactsAsync(connection, transaction, result.InteractionContacts, cancellationToken);
        await InsertSourceProcessingAsync(connection, transaction, result.SourceProcessing, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<InteractionEnrichmentCandidate>> LoadInteractionEnrichmentCandidatesAsync(
        IReadOnlyCollection<string> interactionTypes,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        if (interactionTypes.Count == 0)
        {
            return [];
        }

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();

        var placeholders = new List<string>(interactionTypes.Count);
        int index = 0;
        foreach (string interactionType in interactionTypes)
        {
            string parameterName = $"$interactionType{index++}";
            placeholders.Add(parameterName);
            command.Parameters.AddWithValue(parameterName, interactionType);
        }

        command.Parameters.AddWithValue("$limit", limit ?? int.MaxValue);
        command.CommandText =
            $"""
            SELECT
                i.interaction_id,
                i.interaction_type,
                i.description,
                i.started_at_utc,
                i.ended_at_utc,
                i.location_text,
                i.source_entity_id,
                COALESCE(GROUP_CONCAT(DISTINCT c.display_name), '') AS participant_names
            FROM interactions AS i
            LEFT JOIN interaction_contacts AS ic ON ic.interaction_id = i.interaction_id
            LEFT JOIN contacts AS c ON c.contact_id = ic.contact_id
            LEFT JOIN interaction_attributes AS enriched
                ON enriched.interaction_id = i.interaction_id
                AND enriched.attribute_type = 'llm_enriched'
                AND enriched.source_method = 'llm'
            WHERE i.interaction_type IN ({string.Join(", ", placeholders)})
              AND enriched.id IS NULL
            GROUP BY
                i.interaction_id,
                i.interaction_type,
                i.description,
                i.started_at_utc,
                i.ended_at_utc,
                i.location_text,
                i.source_entity_id
            ORDER BY COALESCE(i.started_at_utc, i.ended_at_utc, i.created_at_utc) DESC
            LIMIT $limit
            """;

        var results = new List<InteractionEnrichmentCandidate>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string participantNames = reader.GetString(7);
            results.Add(
                new InteractionEnrichmentCandidate(
                    reader.GetString(0),
                    reader.GetString(1),
                    GetStringOrNull(reader, 2),
                    GetStringOrNull(reader, 3),
                    GetStringOrNull(reader, 4),
                    GetStringOrNull(reader, 5),
                    reader.GetString(6),
                    participantNames.Length == 0
                        ? []
                        : participantNames
                            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToArray()));
        }

        return results;
    }

    /// <inheritdoc/>
    public async Task<InteractionEnrichmentSource> LoadInteractionEnrichmentSourceAsync(
        string rawDatabasePath,
        string interactionType,
        string sourceEntityId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await AttachRawDatabaseAsync(connection, rawDatabasePath, cancellationToken);

        return interactionType switch
        {
            "email_conversation" => await LoadEmailInteractionSourceAsync(connection, sourceEntityId, cancellationToken),
            "linkedin_conversation" => await LoadLinkedInInteractionSourceAsync(connection, sourceEntityId, cancellationToken),
            "calendar_event" => await LoadCalendarInteractionSourceAsync(connection, sourceEntityId, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported interaction type '{interactionType}'.")
        };
    }

    /// <inheritdoc/>
    public async Task SaveInteractionEnrichmentAsync(
        InteractionEnrichmentResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        await using var connection = OpenConnection();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            UPDATE interactions
            SET summary = $summary
            WHERE interaction_id = $interactionId
            """,
            cancellationToken,
            ("$summary", result.Summary),
            ("$interactionId", result.InteractionId));

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            DELETE FROM interaction_attributes
            WHERE interaction_id = $interactionId
              AND source_method = $sourceMethod
              AND (attribute_type = 'topic' OR attribute_type = $progressAttributeType)
            """,
            cancellationToken,
            ("$interactionId", result.InteractionId),
            ("$sourceMethod", result.SourceMethod),
            ("$progressAttributeType", result.ProgressAttributeType));

        const string insertAttributeSql =
            """
            INSERT INTO interaction_attributes (
                interaction_id,
                attribute_type,
                attribute_value,
                confidence,
                source_method,
                analysis_notes
            )
            VALUES (
                $interactionId,
                $attributeType,
                $attributeValue,
                $confidence,
                $sourceMethod,
                $analysisNotes
            )
            """;

        foreach (string topic in result.Topics.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                insertAttributeSql,
                cancellationToken,
                ("$interactionId", result.InteractionId),
                ("$attributeType", "topic"),
                ("$attributeValue", topic),
                ("$confidence", 0.9),
                ("$sourceMethod", result.SourceMethod),
                ("$analysisNotes", "Generated by LLM enrichment."));
        }

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            insertAttributeSql,
            cancellationToken,
            ("$interactionId", result.InteractionId),
            ("$attributeType", result.ProgressAttributeType),
            ("$attributeValue", result.ProcessedAtUtc),
            ("$confidence", 1.0),
            ("$sourceMethod", result.SourceMethod),
            ("$analysisNotes", "Marks LLM enrichment as completed."));

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> LoadPendingLinkedInProfileUrlsAsync(
        bool force = false,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("$force", force ? 1 : 0);
        command.Parameters.AddWithValue("$limit", limit ?? int.MaxValue);
        command.CommandText =
            """
            SELECT DISTINCT ci.identity_value
            FROM contact_identities AS ci
            LEFT JOIN public_linkedin_profiles AS p
                ON p.linkedin_profile_url = ci.identity_value
            WHERE ci.identity_type = 'linkedin_profile_url'
              AND ci.identity_value LIKE 'https://www.linkedin.com/in/%'
              AND (
                    $force = 1
                    OR p.linkedin_profile_url IS NULL
                    OR COALESCE(p.fetch_status, 0) != 200
                  )
            ORDER BY ci.identity_value
            LIMIT $limit
            """;

        var results = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(reader.GetString(0));
        }

        return results;
    }

    /// <inheritdoc/>
    public async Task UpsertLinkedInProfileAsync(
        LinkedInProfileRecord profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        await using var connection = OpenConnection();

        await ExecuteNonQueryAsync(
            connection,
            transaction: null,
            """
            INSERT INTO public_linkedin_profiles (
                linkedin_profile_url,
                username,
                linkedin_id,
                linkedin_urn,
                fetch_status,
                fetched_at_utc,
                summary,
                headline,
                location,
                industry,
                profile_picture_url,
                follower_count,
                connections_count,
                raw_json
            )
            VALUES (
                $linkedInProfileUrl,
                $username,
                $linkedInId,
                $linkedInUrn,
                $fetchStatus,
                $fetchedAtUtc,
                $summary,
                $headline,
                $location,
                $industry,
                $profilePictureUrl,
                $followerCount,
                $connectionsCount,
                $rawJson
            )
            ON CONFLICT(linkedin_profile_url) DO UPDATE SET
                username = excluded.username,
                linkedin_id = excluded.linkedin_id,
                linkedin_urn = excluded.linkedin_urn,
                fetch_status = excluded.fetch_status,
                fetched_at_utc = excluded.fetched_at_utc,
                summary = excluded.summary,
                headline = excluded.headline,
                location = excluded.location,
                industry = excluded.industry,
                profile_picture_url = excluded.profile_picture_url,
                follower_count = excluded.follower_count,
                connections_count = excluded.connections_count,
                raw_json = excluded.raw_json
            """,
            cancellationToken,
            ("$linkedInProfileUrl", profile.LinkedInProfileUrl),
            ("$username", profile.Username),
            ("$linkedInId", profile.LinkedInId),
            ("$linkedInUrn", profile.LinkedInUrn),
            ("$fetchStatus", profile.FetchStatus),
            ("$fetchedAtUtc", profile.FetchedAtUtc),
            ("$summary", profile.Summary),
            ("$headline", profile.Headline),
            ("$location", profile.Location),
            ("$industry", profile.Industry),
            ("$profilePictureUrl", profile.ProfilePictureUrl),
            ("$followerCount", profile.FollowerCount),
            ("$connectionsCount", profile.ConnectionsCount),
            ("$rawJson", profile.RawJson));
    }

    private static async Task<InteractionEnrichmentSource> LoadEmailInteractionSourceAsync(
        SqliteConnection connection,
        string conversationId,
        CancellationToken cancellationToken)
    {
        var messages = await ReadAllAsync(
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
            FROM raw.email_messages
            WHERE conversation_id = $conversationId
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
            ("$conversationId", conversationId));

        var participants = await ReadAllAsync(
            connection,
            """
            SELECT
                ep.message_id,
                ep.role,
                ep.display_name,
                ep.address,
                ep.ordinal
            FROM raw.email_participants AS ep
            INNER JOIN raw.email_messages AS em ON em.message_id = ep.message_id
            WHERE em.conversation_id = $conversationId
            ORDER BY ep.message_id, ep.ordinal, ep.id
            """,
            static reader => new RawEmailParticipantRecord(
                reader.GetString(0),
                reader.GetString(1),
                GetStringOrNull(reader, 2),
                GetStringOrNull(reader, 3),
                reader.GetInt32(4)),
            cancellationToken,
            ("$conversationId", conversationId));

        string? subject = messages.Select(message => message.Subject).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        return new InteractionEnrichmentSource(
            "email_conversation",
            conversationId,
            subject,
            null,
            null,
            null,
            null,
            messages,
            participants,
            [],
            []);
    }

    private static async Task<InteractionEnrichmentSource> LoadLinkedInInteractionSourceAsync(
        SqliteConnection connection,
        string conversationId,
        CancellationToken cancellationToken)
    {
        var messages = await ReadAllAsync(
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
            FROM raw.linkedin_messages
            WHERE conversation_id = $conversationId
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
            ("$conversationId", conversationId));

        string? subject = messages
            .Select(message => message.Subject)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        string? body = messages
            .Select(message => message.ConversationTitle)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        return new InteractionEnrichmentSource(
            "linkedin_conversation",
            conversationId,
            subject,
            body,
            null,
            null,
            null,
            [],
            [],
            messages,
            []);
    }

    private static async Task<InteractionEnrichmentSource> LoadCalendarInteractionSourceAsync(
        SqliteConnection connection,
        string eventId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("$eventId", eventId);
        command.CommandText =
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
            FROM raw.calendar_events
            WHERE event_id = $eventId
            """;

        RawCalendarEventRecord? calendarEvent = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                calendarEvent = new RawCalendarEventRecord(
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
                    GetStringOrNull(reader, 12));
            }
        }

        if (calendarEvent is null)
        {
            throw new InvalidOperationException($"Raw calendar event '{eventId}' was not found.");
        }

        var attendees = await ReadAllAsync(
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
            FROM raw.calendar_attendees
            WHERE event_id = $eventId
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
            ("$eventId", eventId));

        return new InteractionEnrichmentSource(
            "calendar_event",
            eventId,
            calendarEvent.Subject,
            calendarEvent.BodyContent ?? calendarEvent.BodyPreview,
            calendarEvent.OrganizerName,
            calendarEvent.OrganizerAddress,
            calendarEvent.LocationDisplayName,
            [],
            [],
            [],
            attendees);
    }

    private static async Task InsertContactsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanContactRecord> contacts,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO contacts (
                contact_id,
                display_name,
                given_name,
                family_name,
                primary_company,
                primary_title,
                category,
                strength_score,
                strength_label,
                location_text,
                summary,
                analysis_notes,
                created_at_utc,
                updated_at_utc,
                notes
            )
            VALUES (
                $contactId,
                $displayName,
                $givenName,
                $familyName,
                $primaryCompany,
                $primaryTitle,
                $category,
                $strengthScore,
                $strengthLabel,
                $locationText,
                $summary,
                $analysisNotes,
                $createdAtUtc,
                $updatedAtUtc,
                $notes
            )
            """;

        foreach (var contact in contacts)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$contactId", contact.ContactId),
                ("$displayName", contact.DisplayName),
                ("$givenName", contact.GivenName),
                ("$familyName", contact.FamilyName),
                ("$primaryCompany", contact.PrimaryCompany),
                ("$primaryTitle", contact.PrimaryTitle),
                ("$category", contact.Category),
                ("$strengthScore", contact.StrengthScore),
                ("$strengthLabel", contact.StrengthLabel),
                ("$locationText", contact.LocationText),
                ("$summary", contact.Summary),
                ("$analysisNotes", contact.AnalysisNotes),
                ("$createdAtUtc", contact.CreatedAtUtc),
                ("$updatedAtUtc", contact.UpdatedAtUtc),
                ("$notes", contact.Notes));
        }
    }

    private static async Task InsertContactIdentitiesAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanContactIdentityRecord> identities,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO contact_identities (
                contact_id,
                identity_type,
                identity_value,
                source_system,
                is_primary,
                confidence,
                analysis_notes
            )
            VALUES (
                $contactId,
                $identityType,
                $identityValue,
                $sourceSystem,
                $isPrimary,
                $confidence,
                $analysisNotes
            )
            """;

        foreach (var identity in identities)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$contactId", identity.ContactId),
                ("$identityType", identity.IdentityType),
                ("$identityValue", identity.IdentityValue),
                ("$sourceSystem", identity.SourceSystem),
                ("$isPrimary", identity.IsPrimary ? 1 : 0),
                ("$confidence", identity.Confidence),
                ("$analysisNotes", identity.AnalysisNotes));
        }
    }

    private static async Task InsertContactAttributesAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanContactAttributeRecord> attributes,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO contact_attributes (
                contact_id,
                attribute_type,
                attribute_value,
                attribute_status,
                confidence,
                source_summary,
                source_interaction_id,
                valid_from_utc,
                valid_to_utc,
                analysis_notes
            )
            VALUES (
                $contactId,
                $attributeType,
                $attributeValue,
                $attributeStatus,
                $confidence,
                $sourceSummary,
                $sourceInteractionId,
                $validFromUtc,
                $validToUtc,
                $analysisNotes
            )
            """;

        foreach (var attribute in attributes)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$contactId", attribute.ContactId),
                ("$attributeType", attribute.AttributeType),
                ("$attributeValue", attribute.AttributeValue),
                ("$attributeStatus", attribute.AttributeStatus),
                ("$confidence", attribute.Confidence),
                ("$sourceSummary", attribute.SourceSummary),
                ("$sourceInteractionId", attribute.SourceInteractionId),
                ("$validFromUtc", attribute.ValidFromUtc),
                ("$validToUtc", attribute.ValidToUtc),
                ("$analysisNotes", attribute.AnalysisNotes));
        }
    }

    private static async Task InsertInteractionsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanInteractionRecord> interactions,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO interactions (
                interaction_id,
                interaction_type,
                description,
                summary,
                started_at_utc,
                ended_at_utc,
                location_text,
                source_system,
                source_entity_type,
                source_entity_id,
                confidence,
                analysis_notes,
                created_at_utc
            )
            VALUES (
                $interactionId,
                $interactionType,
                $description,
                $summary,
                $startedAtUtc,
                $endedAtUtc,
                $locationText,
                $sourceSystem,
                $sourceEntityType,
                $sourceEntityId,
                $confidence,
                $analysisNotes,
                $createdAtUtc
            )
            """;

        foreach (var interaction in interactions)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$interactionId", interaction.InteractionId),
                ("$interactionType", interaction.InteractionType),
                ("$description", interaction.Description),
                ("$summary", interaction.Summary),
                ("$startedAtUtc", interaction.StartedAtUtc),
                ("$endedAtUtc", interaction.EndedAtUtc),
                ("$locationText", interaction.LocationText),
                ("$sourceSystem", interaction.SourceSystem),
                ("$sourceEntityType", interaction.SourceEntityType),
                ("$sourceEntityId", interaction.SourceEntityId),
                ("$confidence", interaction.Confidence),
                ("$analysisNotes", interaction.AnalysisNotes),
                ("$createdAtUtc", interaction.CreatedAtUtc));
        }
    }

    private static async Task InsertInteractionContactsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanInteractionContactRecord> interactionContacts,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO interaction_contacts (
                interaction_id,
                contact_id,
                role,
                confidence,
                evidence
            )
            VALUES (
                $interactionId,
                $contactId,
                $role,
                $confidence,
                $evidence
            )
            """;

        foreach (var interactionContact in interactionContacts)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$interactionId", interactionContact.InteractionId),
                ("$contactId", interactionContact.ContactId),
                ("$role", interactionContact.Role),
                ("$confidence", interactionContact.Confidence),
                ("$evidence", interactionContact.Evidence));
        }
    }

    private static async Task InsertSourceProcessingAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<CleanSourceProcessingRecord> sourceProcessingRows,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO source_processing (
                source_system,
                source_entity_type,
                source_entity_id,
                source_title,
                status,
                processed_at_utc,
                matched_contact_ids_json,
                reason
            )
            VALUES (
                $sourceSystem,
                $sourceEntityType,
                $sourceEntityId,
                $sourceTitle,
                $status,
                $processedAtUtc,
                $matchedContactIdsJson,
                $reason
            )
            """;

        foreach (var row in sourceProcessingRows)
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                sql,
                cancellationToken,
                ("$sourceSystem", row.SourceSystem),
                ("$sourceEntityType", row.SourceEntityType),
                ("$sourceEntityId", row.SourceEntityId),
                ("$sourceTitle", row.SourceTitle),
                ("$status", row.Status),
                ("$processedAtUtc", row.ProcessedAtUtc),
                ("$matchedContactIdsJson", row.MatchedContactIdsJson),
                ("$reason", row.Reason));
        }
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

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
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

    private static async Task AttachRawDatabaseAsync(
        SqliteConnection connection,
        string rawDatabasePath,
        CancellationToken cancellationToken)
    {
        await ExecuteNonQueryAsync(
            connection,
            transaction: null,
            "ATTACH DATABASE $rawDatabasePath AS raw;",
            cancellationToken,
            ("$rawDatabasePath", rawDatabasePath));
    }

    private static string? GetStringOrNull(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static bool GetBoolean(SqliteDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && reader.GetInt64(ordinal) != 0;
}
