using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Provides read-only database totals and pending pipeline-work statistics.
/// </summary>
public sealed class StatsService(IEvelynRawRepository rawRepository, EvelynDerivedDbContext derivedDbContext, EvelynSharedDbContext sharedDbContext, ILogger<StatsService> logger)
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
    public async Task<StatsResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Collecting database statistics for raw, derived, and shared databases.");

        var rawTables = await rawRepository.CountRowsByTableAsync(cancellationToken);
        var derivedTables = await CountRowsByTableAsync(derivedDbContext, cancellationToken);
        var sharedTables = await CountRowsByTableAsync(sharedDbContext, cancellationToken);

        int interactionsNeedingEnrichment = await derivedDbContext.Interactions.CountAsync(
            interaction =>
                interaction.NeedsEnrichment &&
                EnrichableInteractionTypes.Contains(interaction.Type),
            cancellationToken);

        int contactsNeedingEnrichment = await derivedDbContext.Contacts.CountAsync(
            contact => contact.NeedsEnrichment,
            cancellationToken);

        int contactIdentitiesNeedingDeduplication = await derivedDbContext.ContactIdentities.CountAsync(
            identity => identity.ContactId == null,
            cancellationToken);

        int contactsNeedingAttribution = await derivedDbContext.Contacts.CountAsync(
            contact =>
                contact.LastRollupUtc == null &&
                contact.Identities.Any(identity =>
                    identity.ContactId == contact.Id &&
                    identity.Type == ContactIdentityType.LinkedInProfileUrl &&
                    identity.SourceCreatedUtc != null),
            cancellationToken);

        int contactsNeedingRollup = await derivedDbContext.Contacts.CountAsync(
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

        return new StatsResult(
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

        // One COUNT(*) query per table is deliberate. Statistics are collected infrequently and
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
