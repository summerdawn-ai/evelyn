using System.Data.Common;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Provides schema creation and ad-hoc query support for the derived Evelyn SQLite database.
/// Specific pipeline read/write methods will be added as the new actors are implemented.
/// </summary>
public sealed class SqliteEvelynDerivedRepository(string databasePath, ILogger<SqliteEvelynDerivedRepository> logger)
    : SqliteManifestRepository(databasePath), IEvelynDerivedRepository
{
    /// <summary>
    /// Executes a read-only query against the derived database.
    /// </summary>
    /// <param name="sql">A SQLite SELECT statement or a CTE starting with <c>WITH</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A list where each element is a dictionary mapping column names to their values.
    /// </returns>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteQueryAsync(
        string sql,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Executing derived query: {Sql}", sql);
        var rows = await ExecuteReadOnlyQueryAsync(sql, cancellationToken);

        logger.LogDebug("Derived query returned {RowCount} row(s)", rows.Count);
        return rows;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                Id,
                ProcessingState,
                SourceKind,
                DisplayName,
                GivenName,
                FamilyName,
                PrimaryCompany,
                PrimaryTitle,
                Category,
                StrengthScore,
                StrengthLabel,
                Summary,
                Notes,
                CreatedAtUtc,
                UpdatedAtUtc
            FROM Contact
            ORDER BY Id;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var contacts = new List<ContactRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            contacts.Add(
                new ContactRecord(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetDouble(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11),
                    reader.IsDBNull(12) ? null : reader.GetString(12),
                    reader.GetString(13),
                    reader.GetString(14)));
        }

        return contacts;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContactIdentityRecord>> LoadContactIdentitiesAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                Id,
                ContactId,
                Kind,
                Value,
                SourceKind,
                IsPrimary,
                Confidence,
                Evidence,
                CreatedAtUtc
            FROM ContactIdentity
            ORDER BY ContactId, Kind, Value;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var identities = new List<ContactIdentityRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            identities.Add(
                new ContactIdentityRecord(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetBoolean(5),
                    reader.IsDBNull(6) ? null : reader.GetDouble(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.GetString(8)));
        }

        return identities;
    }

    /// <inheritdoc />
    public async Task AddContactGraphAsync(
        ContactRecord contact,
        IReadOnlyCollection<ContactIdentityRecord> identities,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await InsertContactAsync(connection, transaction, contact, cancellationToken);

        foreach (var identity in identities)
        {
            await InsertContactIdentityAsync(connection, transaction, identity, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddContactGraphsAsync(
        IReadOnlyCollection<ContactRecordWithIdentities> contacts,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var contact in contacts)
        {
            await InsertContactAsync(connection, transaction, contact, cancellationToken);
            foreach (var identity in contact.Identities)
            {
                await InsertContactIdentityAsync(connection, transaction, identity, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddContactIdentityAsync(
        ContactIdentityRecord identity,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await InsertContactIdentityAsync(connection, null, identity, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContactRecordWithIdentities>> LoadContactsForEnrichmentAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                c.Id,
                c.ProcessingState,
                c.SourceKind,
                c.DisplayName,
                c.GivenName,
                c.FamilyName,
                c.PrimaryCompany,
                c.PrimaryTitle,
                c.Category,
                c.StrengthScore,
                c.StrengthLabel,
                c.Summary,
                c.Notes,
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                ci.Id,
                ci.Kind,
                ci.Value,
                ci.SourceKind,
                ci.IsPrimary,
                ci.Confidence,
                ci.Evidence,
                ci.CreatedAtUtc
            FROM Contact c
            LEFT JOIN ContactIdentity ci ON ci.ContactId = c.Id
            ORDER BY c.Id, ci.Kind, ci.Value, ci.Id;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var contacts = new List<ContactRecordWithIdentities>();
        string? currentContactId = null;
        ContactRecord? currentContact = null;
        List<ContactIdentityRecord>? currentIdentities = null;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string contactId = reader.GetString(0);
            if (!string.Equals(currentContactId, contactId, StringComparison.Ordinal))
            {
                if (currentContact is not null && currentIdentities is not null)
                {
                    contacts.Add(ContactRecordWithIdentities.Create(currentContact, currentIdentities.ToArray()));
                }

                currentContactId = contactId;
                currentContact = new ContactRecord(
                    contactId,
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetDouble(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11),
                    reader.IsDBNull(12) ? null : reader.GetString(12),
                    reader.GetString(13),
                    reader.GetString(14));
                currentIdentities = [];
            }

            if (currentIdentities is not null && !reader.IsDBNull(15))
            {
                currentIdentities.Add(
                    new ContactIdentityRecord(
                        reader.GetString(15),
                        contactId,
                        reader.GetString(16),
                        reader.GetString(17),
                        reader.GetString(18),
                        reader.GetBoolean(19),
                        reader.IsDBNull(20) ? null : reader.GetDouble(20),
                        reader.IsDBNull(21) ? null : reader.GetString(21),
                        reader.GetString(22)));
            }
        }

        if (currentContact is not null && currentIdentities is not null)
        {
            contacts.Add(ContactRecordWithIdentities.Create(currentContact, currentIdentities.ToArray()));
        }

        return contacts;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> LoadLinkedInContactProfileUrlsAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT DISTINCT Value
            FROM ContactIdentity
            WHERE Kind = 'LinkedInProfileUrl'
              AND Value LIKE 'https://www.linkedin.com/in/%'
            ORDER BY Value;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var urls = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            urls.Add(reader.GetString(0));
        }

        return urls;
    }

    /// <inheritdoc />
    public async Task AddInteractionsAsync(
        IReadOnlyCollection<InteractionRecordWithParticipations> interactions,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var interaction in interactions)
        {
            try
            {
                await InsertInteractionAsync(connection, transaction, interaction, cancellationToken);

                foreach (var participation in interaction.Participations)
                {
                    await InsertParticipationAsync(connection, transaction, participation, cancellationToken);
                }
            }
            catch (SqliteException ex)
            {
                string contactIds = string.Join(", ", interaction.Participations.Select(participation => participation.ContactId));
                throw new InvalidOperationException(
                    $"Failed to persist interaction '{interaction.Id}' of type '{interaction.Type}' with source reference '{interaction.SourceReference}' and contact ids [{contactIds}].",
                    ex);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EnrichInteractionContext>> LoadInteractionsForEnrichmentAsync(
        string processingState,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                i.Id,
                i.ProcessingState,
                i.Type,
                i.Title,
                i.Description,
                i.Summary,
                i.IsConfidential,
                i.IsIrrelevant,
                i.StartedAtUtc,
                i.EndedAtUtc,
                i.LocationText,
                i.SourceReference,
                i.CreatedAtUtc,
                i.UpdatedAtUtc,
                c.Id AS LinkedContactId,
                c.DisplayName AS LinkedContactName
            FROM Interaction i
            LEFT JOIN Participation p ON p.InteractionId = i.Id
            LEFT JOIN Contact c ON c.Id = p.ContactId
            WHERE i.ProcessingState = $processingState
            ORDER BY COALESCE(i.StartedAtUtc, i.EndedAtUtc, i.CreatedAtUtc), i.Id, c.DisplayName;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$processingState", processingState);

        var interactions = new List<EnrichInteractionContext>();
        string? currentInteractionId = null;
        InteractionRecord? currentInteraction = null;
        List<string>? currentLinkedNames = null;
        List<string>? currentLinkedIds = null;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string interactionId = reader.GetString(0);
            if (!string.Equals(currentInteractionId, interactionId, StringComparison.Ordinal))
            {
                if (currentInteraction is not null && currentLinkedNames is not null && currentLinkedIds is not null)
                {
                    interactions.Add(
                        new EnrichInteractionContext(
                            currentInteraction,
                            currentLinkedNames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                            currentLinkedIds.Distinct(StringComparer.Ordinal).ToArray()));
                }

                currentInteractionId = interactionId;
                currentInteraction = new InteractionRecord(
                    interactionId,
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetBoolean(6),
                    reader.GetBoolean(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetString(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.GetString(11),
                    reader.GetString(12),
                    reader.GetString(13));
                currentLinkedNames = [];
                currentLinkedIds = [];
            }

            if (currentLinkedNames is not null &&
                !reader.IsDBNull(15) &&
                !string.IsNullOrWhiteSpace(reader.GetString(15)))
            {
                currentLinkedNames.Add(reader.GetString(15));
            }

            if (currentLinkedIds is not null &&
                !reader.IsDBNull(14) &&
                !string.IsNullOrWhiteSpace(reader.GetString(14)))
            {
                currentLinkedIds.Add(reader.GetString(14));
            }
        }

        if (currentInteraction is not null && currentLinkedNames is not null && currentLinkedIds is not null)
        {
            interactions.Add(
                new EnrichInteractionContext(
                    currentInteraction,
                    currentLinkedNames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                    currentLinkedIds.Distinct(StringComparer.Ordinal).ToArray()));
        }

        return interactions;
    }

    /// <inheritdoc />
    public async Task UpdateInteractionFilterAsync(
        string interactionId,
        bool isConfidential,
        bool isIrrelevant,
        string processingState,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Interaction
            SET IsConfidential = $isConfidential,
                IsIrrelevant = $isIrrelevant,
                ProcessingState = $processingState,
                UpdatedAtUtc = $updatedAtUtc
            WHERE Id = $id;
            """;

        command.Parameters.AddWithValue("$isConfidential", isConfidential);
        command.Parameters.AddWithValue("$isIrrelevant", isIrrelevant);
        command.Parameters.AddWithValue("$processingState", processingState);
        command.Parameters.AddWithValue("$updatedAtUtc", FormatUtc(timestampUtc));
        command.Parameters.AddWithValue("$id", interactionId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveInteractionEnrichmentAsync(
        string interactionId,
        string? summary,
        IReadOnlyList<string> topics,
        string processingState,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var updateCommand = connection.CreateCommand())
        {
            updateCommand.Transaction = transaction as SqliteTransaction;
            updateCommand.CommandText = """
                UPDATE Interaction
                SET Summary = $summary,
                    IsConfidential = 0,
                    IsIrrelevant = 0,
                    ProcessingState = $processingState,
                    UpdatedAtUtc = $updatedAtUtc
                WHERE Id = $id;
                """;
            updateCommand.Parameters.AddWithValue("$summary", (object?)summary ?? DBNull.Value);
            updateCommand.Parameters.AddWithValue("$processingState", processingState);
            updateCommand.Parameters.AddWithValue("$updatedAtUtc", FormatUtc(timestampUtc));
            updateCommand.Parameters.AddWithValue("$id", interactionId);
            await updateCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction as SqliteTransaction;
            deleteCommand.CommandText = """
                DELETE FROM InteractionAttribute
                WHERE InteractionId = $interactionId
                  AND Type IN ('Topic', 'LlmEnriched');
                """;
            deleteCommand.Parameters.AddWithValue("$interactionId", interactionId);
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var attribute = InteractionAttributeRecord.Create(
                interactionId,
                "Topic",
                topic,
                "Llm",
                0.9,
                null,
                timestampUtc);
            await InsertInteractionAttributeAsync(connection, transaction, attribute, cancellationToken);
        }

        var progressAttribute = InteractionAttributeRecord.Create(
            interactionId,
            "LlmEnriched",
            FormatUtc(timestampUtc),
            "Llm",
            1.0,
            null,
            timestampUtc);
        await InsertInteractionAttributeAsync(connection, transaction, progressAttribute, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveContactEnrichmentAsync(
        string contactId,
        string? summary,
        IReadOnlyList<string> topics,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var updateCommand = connection.CreateCommand())
        {
            updateCommand.Transaction = transaction as SqliteTransaction;
            updateCommand.CommandText = """
                UPDATE Contact
                SET Summary = $summary,
                    UpdatedAtUtc = $updatedAtUtc
                WHERE Id = $id;
                """;
            updateCommand.Parameters.AddWithValue("$summary", (object?)summary ?? DBNull.Value);
            updateCommand.Parameters.AddWithValue("$updatedAtUtc", FormatUtc(timestampUtc));
            updateCommand.Parameters.AddWithValue("$id", contactId);
            await updateCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction as SqliteTransaction;
            deleteCommand.CommandText = """
                DELETE FROM ContactAttribute
                WHERE ContactId = $contactId
                  AND Type IN ('Topic', 'LlmEnriched');
                """;
            deleteCommand.Parameters.AddWithValue("$contactId", contactId);
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var attribute = ContactAttributeRecord.Create(
                contactId,
                "Topic",
                topic,
                "Llm",
                0.9,
                null,
                timestampUtc);
            await InsertContactAttributeAsync(connection, transaction, attribute, cancellationToken);
        }

        var progressAttribute = ContactAttributeRecord.Create(
            contactId,
            "LlmEnriched",
            FormatUtc(timestampUtc),
            "Llm",
            1.0,
            null,
            timestampUtc);
        await InsertContactAttributeAsync(connection, transaction, progressAttribute, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddParticipationsAsync(
        IReadOnlyCollection<ParticipationRecord> participations,
        CancellationToken cancellationToken = default)
    {
        if (participations.Count == 0)
        {
            return;
        }

        await using var connection = OpenConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var participation in participations)
        {
            await InsertParticipationAsync(connection, transaction, participation, cancellationToken, ignoreConflicts: true);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM ContactAttribute;
            DELETE FROM InteractionAttribute;
            DELETE FROM Participation;
            DELETE FROM Interaction;
            DELETE FROM ContactIdentity;
            DELETE FROM Contact;
            """;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertContactAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        ContactRecord contact,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO Contact (
                Id,
                ProcessingState,
                SourceKind,
                DisplayName,
                GivenName,
                FamilyName,
                PrimaryCompany,
                PrimaryTitle,
                Category,
                StrengthScore,
                StrengthLabel,
                Summary,
                Notes,
                CreatedAtUtc,
                UpdatedAtUtc
            )
            VALUES (
                $id,
                $processingState,
                $sourceKind,
                $displayName,
                $givenName,
                $familyName,
                $primaryCompany,
                $primaryTitle,
                $category,
                $strengthScore,
                $strengthLabel,
                $summary,
                $notes,
                $createdAtUtc,
                $updatedAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", contact.Id);
        command.Parameters.AddWithValue("$processingState", contact.ProcessingState);
        command.Parameters.AddWithValue("$sourceKind", contact.SourceKind);
        command.Parameters.AddWithValue("$displayName", contact.DisplayName);
        command.Parameters.AddWithValue("$givenName", (object?)contact.GivenName ?? DBNull.Value);
        command.Parameters.AddWithValue("$familyName", (object?)contact.FamilyName ?? DBNull.Value);
        command.Parameters.AddWithValue("$primaryCompany", (object?)contact.PrimaryCompany ?? DBNull.Value);
        command.Parameters.AddWithValue("$primaryTitle", (object?)contact.PrimaryTitle ?? DBNull.Value);
        command.Parameters.AddWithValue("$category", (object?)contact.Category ?? DBNull.Value);
        command.Parameters.AddWithValue("$strengthScore", (object?)contact.StrengthScore ?? DBNull.Value);
        command.Parameters.AddWithValue("$strengthLabel", (object?)contact.StrengthLabel ?? DBNull.Value);
        command.Parameters.AddWithValue("$summary", (object?)contact.Summary ?? DBNull.Value);
        command.Parameters.AddWithValue("$notes", (object?)contact.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAtUtc", contact.CreatedAtUtc);
        command.Parameters.AddWithValue("$updatedAtUtc", contact.UpdatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertContactIdentityAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        ContactIdentityRecord identity,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO ContactIdentity (
                Id,
                ContactId,
                Kind,
                Value,
                SourceKind,
                IsPrimary,
                Confidence,
                Evidence,
                CreatedAtUtc
            )
            VALUES (
                $id,
                $contactId,
                $kind,
                $value,
                $sourceKind,
                $isPrimary,
                $confidence,
                $evidence,
                $createdAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", identity.Id);
        command.Parameters.AddWithValue("$contactId", identity.ContactId);
        command.Parameters.AddWithValue("$kind", identity.Kind);
        command.Parameters.AddWithValue("$value", identity.Value);
        command.Parameters.AddWithValue("$sourceKind", identity.SourceKind);
        command.Parameters.AddWithValue("$isPrimary", identity.IsPrimary);
        command.Parameters.AddWithValue("$confidence", (object?)identity.Confidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$evidence", (object?)identity.Evidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAtUtc", identity.CreatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertContactAttributeAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        ContactAttributeRecord attribute,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO ContactAttribute (
                Id,
                ContactId,
                Type,
                Value,
                SourceMethod,
                Confidence,
                Evidence,
                CreatedAtUtc
            )
            VALUES (
                $id,
                $contactId,
                $type,
                $value,
                $sourceMethod,
                $confidence,
                $evidence,
                $createdAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", attribute.Id);
        command.Parameters.AddWithValue("$contactId", attribute.ContactId);
        command.Parameters.AddWithValue("$type", attribute.Type);
        command.Parameters.AddWithValue("$value", attribute.Value);
        command.Parameters.AddWithValue("$sourceMethod", (object?)attribute.SourceMethod ?? DBNull.Value);
        command.Parameters.AddWithValue("$confidence", (object?)attribute.Confidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$evidence", (object?)attribute.Evidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAtUtc", attribute.CreatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertInteractionAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        InteractionRecord interaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO Interaction (
                Id,
                ProcessingState,
                Type,
                Title,
                Description,
                Summary,
                IsConfidential,
                IsIrrelevant,
                StartedAtUtc,
                EndedAtUtc,
                LocationText,
                SourceReference,
                CreatedAtUtc,
                UpdatedAtUtc
            )
            VALUES (
                $id,
                $processingState,
                $type,
                $title,
                $description,
                $summary,
                $isConfidential,
                $isIrrelevant,
                $startedAtUtc,
                $endedAtUtc,
                $locationText,
                $sourceReference,
                $createdAtUtc,
                $updatedAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", interaction.Id);
        command.Parameters.AddWithValue("$processingState", interaction.ProcessingState);
        command.Parameters.AddWithValue("$type", interaction.Type);
        command.Parameters.AddWithValue("$title", (object?)interaction.Title ?? DBNull.Value);
        command.Parameters.AddWithValue("$description", (object?)interaction.Description ?? DBNull.Value);
        command.Parameters.AddWithValue("$summary", (object?)interaction.Summary ?? DBNull.Value);
        command.Parameters.AddWithValue("$isConfidential", interaction.IsConfidential);
        command.Parameters.AddWithValue("$isIrrelevant", interaction.IsIrrelevant);
        command.Parameters.AddWithValue("$startedAtUtc", (object?)interaction.StartedAtUtc ?? DBNull.Value);
        command.Parameters.AddWithValue("$endedAtUtc", (object?)interaction.EndedAtUtc ?? DBNull.Value);
        command.Parameters.AddWithValue("$locationText", (object?)interaction.LocationText ?? DBNull.Value);
        command.Parameters.AddWithValue("$sourceReference", interaction.SourceReference);
        command.Parameters.AddWithValue("$createdAtUtc", interaction.CreatedAtUtc);
        command.Parameters.AddWithValue("$updatedAtUtc", interaction.UpdatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertParticipationAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        ParticipationRecord participation,
        CancellationToken cancellationToken,
        bool ignoreConflicts = false)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = $"""
            INSERT {(ignoreConflicts ? "OR IGNORE " : string.Empty)}INTO Participation (
                Id,
                InteractionId,
                ContactId,
                LinkKind,
                SourceMethod,
                Confidence,
                Evidence,
                CreatedAtUtc,
                UpdatedAtUtc
            )
            VALUES (
                $id,
                $interactionId,
                $contactId,
                $linkKind,
                $sourceMethod,
                $confidence,
                $evidence,
                $createdAtUtc,
                $updatedAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", participation.Id);
        command.Parameters.AddWithValue("$interactionId", participation.InteractionId);
        command.Parameters.AddWithValue("$contactId", participation.ContactId);
        command.Parameters.AddWithValue("$linkKind", participation.LinkKind);
        command.Parameters.AddWithValue("$sourceMethod", participation.SourceMethod);
        command.Parameters.AddWithValue("$confidence", (object?)participation.Confidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$evidence", (object?)participation.Evidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAtUtc", participation.CreatedAtUtc);
        command.Parameters.AddWithValue("$updatedAtUtc", participation.UpdatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertInteractionAttributeAsync(
        SqliteConnection connection,
        DbTransaction? transaction,
        InteractionAttributeRecord attribute,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO InteractionAttribute (
                Id,
                InteractionId,
                Type,
                Value,
                SourceMethod,
                Confidence,
                Evidence,
                CreatedAtUtc
            )
            VALUES (
                $id,
                $interactionId,
                $type,
                $value,
                $sourceMethod,
                $confidence,
                $evidence,
                $createdAtUtc
            );
            """;

        command.Parameters.AddWithValue("$id", attribute.Id);
        command.Parameters.AddWithValue("$interactionId", attribute.InteractionId);
        command.Parameters.AddWithValue("$type", attribute.Type);
        command.Parameters.AddWithValue("$value", attribute.Value);
        command.Parameters.AddWithValue("$sourceMethod", (object?)attribute.SourceMethod ?? DBNull.Value);
        command.Parameters.AddWithValue("$confidence", (object?)attribute.Confidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$evidence", (object?)attribute.Evidence ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAtUtc", attribute.CreatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
}
