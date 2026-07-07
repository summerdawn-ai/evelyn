using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Provides read-only administrative statistics over the Evelyn databases.
/// </summary>
public sealed class AdminService(IEvelynRawRepository rawRepository, EvelynDerivedDbContext derivedDbContext, EvelynSharedDbContext sharedDbContext, ILogger<AdminService> logger)
{
    private static readonly IReadOnlyList<InteractionType> EnrichableInteractionTypes =
    [
        InteractionType.EmailConversation,
        InteractionType.LinkedInConversation,
        InteractionType.CalendarEvent,
    ];

    /// <summary>
    /// Gets the current row totals and refinement queue sizes.
    /// </summary>
    public async Task<AdminStatusResults> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Collecting database statistics for raw, derived, and shared databases.");

        var rawTables = await rawRepository.CountRowsByTableAsync(cancellationToken);
        var derivedTables = await CountRowsByTableAsync(derivedDbContext, cancellationToken);
        var sharedTables = await CountRowsByTableAsync(sharedDbContext, cancellationToken);

        int interactionsNeedingEnrichment = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            derivedDbContext.Interactions,
            interaction =>
                interaction.NeedsEnrichment &&
                EnrichableInteractionTypes.Contains(interaction.Type),
            cancellationToken);

        int contactsNeedingEnrichment = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            derivedDbContext.Contacts,
            contact => contact.NeedsEnrichment,
            cancellationToken);

        int contactIdentitiesNeedingDeduplication = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            derivedDbContext.ContactIdentities,
            identity => identity.ContactId == null,
            cancellationToken);

        int contactsNeedingAttribution = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            derivedDbContext.Contacts,
            contact =>
                contact.LastRollupUtc == null &&
                contact.Identities.Any(identity =>
                    identity.ContactId == contact.Id &&
                    identity.Type == ContactIdentityType.LinkedInProfileUrl &&
                    identity.SourceCreatedUtc != null),
            cancellationToken);

        int contactsNeedingRollup = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            derivedDbContext.Contacts,
            contact =>
                derivedDbContext.Participations.Any(participation =>
                    participation.ContactIdentity.ContactId == contact.Id &&
                    !participation.Interaction.NeedsEnrichment &&
                    !participation.Interaction.IsConfidential &&
                    !participation.Interaction.IsIrrelevant &&
                    (contact.LastRollupUtc == null ||
                        participation.Interaction.LastUpdatedUtc > contact.LastRollupUtc ||
                        participation.LastUpdatedUtc > contact.LastRollupUtc)),
            cancellationToken);

        return new AdminStatusResults(
            rawTables,
            derivedTables,
            sharedTables,
            interactionsNeedingEnrichment,
            contactsNeedingEnrichment,
            contactIdentitiesNeedingDeduplication,
            contactsNeedingAttribution,
            contactsNeedingRollup);
    }

    private static async Task<IReadOnlyDictionary<string, int>> CountRowsByTableAsync(EvelynDbContextBase dbContext, CancellationToken cancellationToken)
    {
        // Discover table names from sqlite_master rather than maintaining a hardcoded list so the
        // status report automatically covers any tables added during schema evolution.
        var tableNames = await dbContext.ExecuteReadOnlyQueryAsync(
            """
            SELECT name
            FROM sqlite_master
            WHERE type = 'table'
              AND name NOT LIKE 'sqlite_%'
              AND name <> '__EFMigrationsHistory'
            ORDER BY name
            """,
            cancellationToken);

        // One COUNT(*) query per table is deliberate. This is an infrequent admin call and
        // SQLite makes COUNT(*) on a table cheap, so the N+1 pattern is acceptable here.
        var tableCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in tableNames)
        {
            if (!row.TryGetValue("name", out object? tableNameValue) || tableNameValue is not string tableName)
            {
                throw new InvalidOperationException("A SQLite table name could not be read while collecting database statistics.");
            }

            var countRows = await dbContext.ExecuteReadOnlyQueryAsync(
                $"SELECT COUNT(*) AS RowCount FROM {tableName}",
                cancellationToken);

            if (countRows.Count != 1 || !countRows[0].TryGetValue("RowCount", out object? countValue))
            {
                throw new InvalidOperationException($"The row count query for SQLite table '{tableName}' did not return a single result.");
            }

            tableCounts[tableName] = Convert.ToInt32(countValue);
        }

        return tableCounts;
    }
}
