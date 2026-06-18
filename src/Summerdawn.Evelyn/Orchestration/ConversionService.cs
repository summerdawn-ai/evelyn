using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Coordinates stage-two conversion from raw imported source data into the derived contact and interaction graph.
/// </summary>
public sealed class ConversionService(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext, ContactConverter contactConverter, EmailConversationSplitter emailConversationSplitter, EmailInteractionConverter emailInteractionConverter, LinkedInConversationSplitter linkedInConversationSplitter, LinkedInInteractionConverter linkedInInteractionConverter, EventInteractionConverter eventInteractionConverter, IContactManager contactManager, ILogger<ConversionService> logger)
{
    /// <summary>
    /// Rebuilds the derived graph from the current raw snapshot by converting contacts first and interactions afterwards.
    /// </summary>
    /// <param name="cancellationToken">Cancels the conversion run.</param>
    public async Task<ConversionResult> ConvertAsync(CancellationToken cancellationToken = default)
    {
        // Load the raw snapshot once, then rebuild the derived store from that stable stage-two input.
        var snapshot = await rawRepository.LoadRawEnrichmentSnapshotAsync(cancellationToken);

        logger.LogInformation("Starting stage-two conversion from the configured raw repository.");
        logger.LogInformation(
            "Raw snapshot contains {ContactCount} contacts, {LinkedInConnectionCount} LinkedIn connections, {EmailMessageCount} email messages, {LinkedInMessageCount} LinkedIn messages, and {CalendarEventCount} calendar events.",
            snapshot.Contacts.Count, snapshot.LinkedInConnections.Count, snapshot.EmailMessages.Count, snapshot.LinkedInMessages.Count, snapshot.CalendarEvents.Count);

        await dbContext.CreateAsync(cancellationToken);
        await dbContext.MigrateAsync(cancellationToken);
        await ResetDerivedAsync(cancellationToken);

        // Seed Outlook-backed contacts first and persist standalone LinkedIn identities alongside them.
        var convertedContacts = contactConverter.ConvertContacts(snapshot.Contacts);
        var linkedInIdentities = contactConverter.ConvertLinkedInIdentities(snapshot.LinkedInConnections);
        await dbContext.Contacts.AddRangeAsync(convertedContacts, cancellationToken);
        await dbContext.ContactIdentities.AddRangeAsync(linkedInIdentities, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        await contactManager.InitializeAsync(cancellationToken);
        int sourceNoteCount = convertedContacts.Sum(contact => contact.Notes.Count);
        logger.LogInformation(
            "Finished contact conversion with {ContactCount} contacts and {SourceNoteCount} source notes.",
            convertedContacts.Count,
            sourceNoteCount);

        // Convert each source stream separately before merging the collated interactions into one write batch.
        var emailConversations = emailConversationSplitter.Split(snapshot.EmailMessages);
        logger.LogInformation("Starting email conversation conversion for {ConversationCount} conversations.", emailConversations.Count);
        var emailInteractions = await emailInteractionConverter.ConvertAsync(emailConversations, cancellationToken);
        logger.LogInformation("Finished email conversation conversion with {InteractionCount} interactions.", emailInteractions.Count);

        var linkedInConversations = linkedInConversationSplitter.Split(snapshot.LinkedInMessages);
        logger.LogInformation("Starting LinkedIn conversation conversion for {ConversationCount} conversations.", linkedInConversations.Count);
        var linkedInInteractions = await linkedInInteractionConverter.ConvertAsync(linkedInConversations, cancellationToken);
        logger.LogInformation("Finished LinkedIn conversation conversion with {InteractionCount} interactions.", linkedInInteractions.Count);

        logger.LogInformation("Starting calendar event conversion for {EventCount} events.", snapshot.CalendarEvents.Count);
        var eventInteractions = await eventInteractionConverter.ConvertAsync(snapshot.CalendarEvents, cancellationToken);
        logger.LogInformation("Finished calendar event conversion with {InteractionCount} interactions.", eventInteractions.Count);

        InteractionEntity[] allInteractions =
        [
            .. emailInteractions,
            .. linkedInInteractions,
            .. eventInteractions,
        ];

        // Refuse to persist the batch if any participation still points at a missing contact id.
        await EnsureParticipationContactsExistAsync(allInteractions, cancellationToken);
        logger.LogInformation("Persisting {InteractionCount} converted interactions.", allInteractions.Length);
        await dbContext.Interactions.AddRangeAsync(allInteractions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        // Build run statistics after persistence so counts reflect the stored derived graph rather than only in-memory batches.
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["contacts_total"] = await CountContactsAsync(cancellationToken),
            ["seed_contacts_total"] = convertedContacts.Count,
            ["outlook_contacts_total"] = snapshot.Contacts.Count,
            ["linkedin_connections_total"] = snapshot.LinkedInConnections.Count,
            ["source_notes_total"] = sourceNoteCount,
            ["email_conversations_total"] = emailInteractions.Count,
            ["linkedin_conversations_total"] = linkedInInteractions.Count,
            ["calendar_events_total"] = eventInteractions.Count,
            ["interactions_total"] = allInteractions.Length,
        };

        foreach (var group in allInteractions
            .GroupBy(interaction => interaction.Type)
            .OrderBy(group => group.Key))
        {
            stats[$"interaction_type_{group.Key}"] = group.Count();
        }

        int contactIdentityCount = await CountContactIdentitiesAsync(cancellationToken);
        const string completionMessage =
            "Finished stage-two conversion with {ContactCount} contacts, "
            + "{InteractionCount} interactions, and {ContactIdentityCount} identities";
        logger.LogInformation(completionMessage, stats["contacts_total"], allInteractions.Length, contactIdentityCount);

        return new ConversionResult(stats["contacts_total"], contactIdentityCount, allInteractions.Length, stats);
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
    /// Verifies that every participation row points at a persisted contact identity.
    /// </summary>
    private async Task EnsureParticipationContactsExistAsync(IReadOnlyCollection<InteractionEntity> interactions, CancellationToken cancellationToken)
    {
        var existingContactIdentityIds = (await dbContext.ContactIdentities.AsNoTracking().Select(identity => identity.Id).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        string[] missingContactIdentityIds = interactions
            .SelectMany(interaction => interaction.Participations.Select(participation => participation.ContactIdentityId))
            .Distinct(StringComparer.Ordinal)
            .Where(contactIdentityId => !existingContactIdentityIds.Contains(contactIdentityId))
            .OrderBy(contactIdentityId => contactIdentityId, StringComparer.Ordinal)
            .ToArray();

        if (missingContactIdentityIds.Length > 0)
        {
            string missingSample = string.Join(", ", missingContactIdentityIds.Take(10));
            throw new InvalidOperationException(
                $"Cannot persist interactions because {missingContactIdentityIds.Length} participation "
                + "contact identity ids are missing from the derived database. "
                + $"Sample: {missingSample}");
        }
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
