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
    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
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
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction as SqliteTransaction;
        command.CommandText = """
            INSERT INTO Participation (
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
}
