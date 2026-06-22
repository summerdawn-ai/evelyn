using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Coordinates stage-two conversion from raw imported source data into the derived contact and interaction graph.
/// </summary>
public sealed class ConversionService(EvelynDerivedDbContext dbContext, ContactConversionWorker contactConversionWorker,
    LinkedInConnectionConversionWorker linkedInConnectionWorker, EmailConversationConversionWorker emailConversationWorker,
    LinkedInConversationConversionWorker linkedInConversationWorker, CalendarEventConversionWorker calendarEventWorker, ILogger<ConversionService> logger)
{
    /// <summary>
    /// Rebuilds the derived graph from the current raw data by converting contacts first and interactions afterwards.
    /// </summary>
    /// <param name="cancellationToken">Cancels the conversion run.</param>
    public async Task<ConversionResult> ConvertAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting stage-two conversion from the configured raw repository.");

        await dbContext.CreateAsync(cancellationToken);
        await dbContext.MigrateAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ResetDerivedAsync(cancellationToken);

        var outlookContacts = await contactConversionWorker.RunAsync(cancellationToken);
        var linkedInConnections = await linkedInConnectionWorker.RunAsync(cancellationToken);
        var emailConversations = await emailConversationWorker.RunAsync(cancellationToken);
        var linkedInConversations = await linkedInConversationWorker.RunAsync(cancellationToken);
        var calendarEvents = await calendarEventWorker.RunAsync(cancellationToken);

        // Build run statistics after persistence so counts reflect the stored derived graph rather than only in-memory batches.
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["contacts_total"] = await CountContactsAsync(cancellationToken),
            ["seed_contacts_total"] = outlookContacts.ConvertedContactCount,
            ["outlook_contacts_total"] = outlookContacts.SourceContactCount,
            ["linkedin_connections_total"] = linkedInConnections.SourceConnectionCount,
            ["source_notes_total"] = outlookContacts.SourceNoteCount,
            ["email_conversations_total"] = emailConversations.ConversationCount,
            ["linkedin_conversations_total"] = linkedInConversations.ConversationCount,
            ["calendar_events_total"] = calendarEvents.SourceEventCount,
            ["interactions_total"] = emailConversations.InteractionCount + linkedInConversations.InteractionCount + calendarEvents.InteractionCount,
        };

        var interactionTypeCounts = await dbContext.Interactions.AsNoTracking()
            .GroupBy(interaction => interaction.Type)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        foreach (var group in interactionTypeCounts
            .OrderBy(group => group.Key))
        {
            stats[$"interaction_type_{group.Key}"] = group.Count;
        }

        int contactIdentityCount = await CountContactIdentitiesAsync(cancellationToken);
        const string completionMessage =
            "Finished stage-two conversion with {ContactCount} contacts, "
            + "{InteractionCount} interactions, and {ContactIdentityCount} identities";
        logger.LogInformation(completionMessage, stats["contacts_total"], stats["interactions_total"], contactIdentityCount);
        await transaction.CommitAsync(cancellationToken);

        return new ConversionResult(stats["contacts_total"], contactIdentityCount, stats["interactions_total"], stats);
    }

    /// <summary>
    /// Loads the persisted derived-contact count for run statistics.
    /// </summary>
    private async Task<int> CountContactsAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Contacts.CountAsync(cancellationToken);
    }

    /// <summary>
    /// Loads the persisted derived contact-identity count for run statistics.
    /// </summary>
    private async Task<int> CountContactIdentitiesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.ContactIdentities.CountAsync(cancellationToken);
    }

    private async Task ResetDerivedAsync(CancellationToken cancellationToken)
    {
        foreach (string sql in new[]
        {
            "DELETE FROM InteractionAttribute;",
            "DELETE FROM ContactAttribute;",
            "DELETE FROM Participation;",
            "DELETE FROM ContactIdentity;",
            "DELETE FROM Interaction;",
            "DELETE FROM Contact;",
        })
        {
            await dbContext.Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }

        dbContext.ChangeTracker.Clear();
    }
}
