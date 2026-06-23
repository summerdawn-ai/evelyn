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
    /// Incrementally updates the derived graph from the current raw data by converting contacts first and interactions afterwards.
    /// </summary>
    /// <param name="cancellationToken">Cancels the conversion run.</param>
    public async Task<ConversionResult> ConvertAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting stage-two conversion from the configured raw repository.");

        await dbContext.CreateAsync(cancellationToken);
        await dbContext.MigrateAsync(cancellationToken);

        var outlookContacts = await contactConversionWorker.RunAsync(cancellationToken);
        var linkedInConnections = await linkedInConnectionWorker.RunAsync(cancellationToken);
        var emailConversations = await emailConversationWorker.RunAsync(cancellationToken);
        var linkedInConversations = await linkedInConversationWorker.RunAsync(cancellationToken);
        var calendarEvents = await calendarEventWorker.RunAsync(cancellationToken);

        // Build run statistics after persistence so counts reflect the stored derived graph rather than only in-memory batches.
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["contacts_total"] = await CountContactsAsync(cancellationToken),
            ["outlook_contacts_total"] = outlookContacts.SourceContactCount,
            ["outlook_contacts_created"] = outlookContacts.CreatedContactCount,
            ["outlook_contacts_updated"] = outlookContacts.UpdatedContactCount,
            ["outlook_contacts_skipped"] = outlookContacts.SkippedContactCount,
            ["linkedin_connections_total"] = linkedInConnections.SourceConnectionCount,
            ["linkedin_connections_created"] = linkedInConnections.CreatedIdentityCount,
            ["linkedin_connections_updated"] = linkedInConnections.UpdatedIdentityCount,
            ["linkedin_connections_skipped"] = linkedInConnections.SkippedIdentityCount,
            ["source_notes_total"] = outlookContacts.SourceNoteCount,
            ["email_conversations_total"] = emailConversations.ConversationCount,
            ["email_conversations_created"] = emailConversations.CreatedInteractionCount,
            ["email_conversations_updated"] = emailConversations.UpdatedInteractionCount,
            ["email_conversations_skipped"] = emailConversations.SkippedInteractionCount,
            ["linkedin_conversations_total"] = linkedInConversations.ConversationCount,
            ["linkedin_conversations_created"] = linkedInConversations.CreatedInteractionCount,
            ["linkedin_conversations_updated"] = linkedInConversations.UpdatedInteractionCount,
            ["linkedin_conversations_skipped"] = linkedInConversations.SkippedInteractionCount,
            ["calendar_events_total"] = calendarEvents.SourceEventCount,
            ["calendar_events_created"] = calendarEvents.CreatedInteractionCount,
            ["calendar_events_updated"] = calendarEvents.UpdatedInteractionCount,
            ["calendar_events_skipped"] = calendarEvents.SkippedInteractionCount,
            ["interactions_total"] = await CountInteractionsAsync(cancellationToken),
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

    /// <summary>
    /// Loads the persisted derived interaction count for run statistics.
    /// </summary>
    private async Task<int> CountInteractionsAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Interactions.CountAsync(cancellationToken);
    }
}
