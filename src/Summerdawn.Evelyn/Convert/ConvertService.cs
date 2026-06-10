using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Coordinates the end-to-end stage-two conversion phase.
/// </summary>
public sealed class ConvertService(
    IEvelynRawRepository rawRepository, Func<string?, IEvelynRawRepository> rawRepositoryFactory,
    EvelynDerivedDbContext dbContext, ContactConverter contactConverter,
    ContactSeedInteractionBuilder contactSeedInteractionBuilder, EmailConversationSplitter emailConversationSplitter,
    EmailInteractionConverter emailInteractionConverter, LinkedInConversationSplitter linkedInConversationSplitter,
    LinkedInInteractionConverter linkedInInteractionConverter, EventInteractionConverter eventInteractionConverter,
    IContactManager contactManager, ILogger<ConvertService> logger)
{
    /// <summary>
    /// Runs the conversion phase.
    /// </summary>
    /// <param name="rawDatabasePath">The raw database path to convert from.</param>
    /// <param name="cancellationToken">Cancels the conversion run.</param>
    public async Task<ConvertRunResult> RunAsync(string? rawDatabasePath = null, CancellationToken cancellationToken = default)
    {
        var snapshot = rawDatabasePath is null
            ? await rawRepository.LoadRawEnrichmentSnapshotAsync(cancellationToken)
            : await rawRepositoryFactory(rawDatabasePath).LoadRawEnrichmentSnapshotAsync(cancellationToken);

        string effectiveRawDatabasePath = rawDatabasePath ?? "configured raw database";
        logger.LogInformation(
            "Starting stage-two conversion from raw database {RawDatabasePath}", effectiveRawDatabasePath);
        logger.LogInformation(
            "Raw snapshot contains {ContactCount} contacts, {LinkedInConnectionCount} LinkedIn connections, {EmailMessageCount} email messages, {LinkedInMessageCount} LinkedIn messages, and {CalendarEventCount} calendar events.",
            snapshot.Contacts.Count, snapshot.LinkedInConnections.Count, snapshot.EmailMessages.Count, snapshot.LinkedInMessages.Count, snapshot.CalendarEvents.Count);

        await dbContext.CreateAsync(cancellationToken);
        await dbContext.MigrateAsync(cancellationToken);
        await ResetDerivedAsync(cancellationToken);

        var convertedContacts = contactConverter.Convert(snapshot.Contacts, snapshot.LinkedInConnections);
        var contactSeedInteractions = contactSeedInteractionBuilder.Build(convertedContacts);
        await dbContext.Contacts.AddRangeAsync(convertedContacts.Select(contact => contact.Contact), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        await contactManager.InitializeAsync(cancellationToken);
        logger.LogInformation(
            "Finished contact conversion with {ContactCount} contacts and {SeedInteractionCount} seed interactions.",
            convertedContacts.Count, contactSeedInteractions.Count);

        var emailConversations = emailConversationSplitter.Split(snapshot.EmailMessages);
        logger.LogInformation("Starting email conversation conversion for {ConversationCount} conversations.", emailConversations.Count);
        var emailInteractions = await emailInteractionConverter.ConvertAsync(emailConversations,
            snapshot.EmailParticipants,
            cancellationToken);
        logger.LogInformation(
            "Finished email conversation conversion with {InteractionCount} interactions.",
            emailInteractions.Count);

        var linkedInConversations = linkedInConversationSplitter.Split(snapshot.LinkedInMessages);
        logger.LogInformation("Starting LinkedIn conversation conversion for {ConversationCount} conversations.", linkedInConversations.Count);
        var linkedInInteractions = await linkedInInteractionConverter.ConvertAsync(linkedInConversations,
            cancellationToken);
        logger.LogInformation(
            "Finished LinkedIn conversation conversion with {InteractionCount} interactions.",
            linkedInInteractions.Count);

        logger.LogInformation("Starting calendar event conversion for {EventCount} events.", snapshot.CalendarEvents.Count);
        var eventInteractions = await eventInteractionConverter.ConvertAsync(snapshot.CalendarEvents, snapshot.CalendarAttendees, cancellationToken);
        logger.LogInformation(
            "Finished calendar event conversion with {InteractionCount} interactions.",
            eventInteractions.Count);

        InteractionEntity[] allInteractions =
        [
            .. contactSeedInteractions,
            .. emailInteractions,
            .. linkedInInteractions,
            .. eventInteractions,
        ];

        await EnsureParticipationContactsExistAsync(allInteractions, cancellationToken);
        logger.LogInformation("Persisting {InteractionCount} converted interactions.", allInteractions.Length);
        await dbContext.Interactions.AddRangeAsync(allInteractions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["contacts_total"] = await CountContactsAsync(cancellationToken),
            ["seed_contacts_total"] = convertedContacts.Count,
            ["outlook_contacts_total"] = snapshot.Contacts.Count,
            ["linkedin_connections_total"] = snapshot.LinkedInConnections.Count,
            ["email_conversations_total"] = emailInteractions.Count,
            ["linkedin_conversations_total"] = linkedInInteractions.Count,
            ["calendar_events_total"] = eventInteractions.Count,
            ["seed_interactions_total"] = contactSeedInteractions.Count,
            ["interactions_total"] = allInteractions.Length,
        };

        foreach (var group in allInteractions
            .GroupBy(interaction => interaction.Type, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            stats[$"interaction_type_{group.Key}"] = group.Count();
        }

        int contactIdentityCount = await CountContactIdentitiesAsync(cancellationToken);
        const string completionMessage =
            "Finished stage-two conversion with {ContactCount} contacts, "
            + "{InteractionCount} interactions, and {ContactIdentityCount} identities";
        logger.LogInformation(completionMessage, stats["contacts_total"], allInteractions.Length, contactIdentityCount);

        return new ConvertRunResult(stats["contacts_total"], contactIdentityCount, allInteractions.Length, stats);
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
    /// Verifies that every participation row points at a contact graph already staged for persistence.
    /// </summary>
    private async Task EnsureParticipationContactsExistAsync(IReadOnlyCollection<InteractionEntity> interactions, CancellationToken cancellationToken)
    {
        var existingContactIds = (await dbContext.Contacts.AsNoTracking().Select(contact => contact.Id).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        string[] missingContactIds = interactions
            .SelectMany(interaction => interaction.Participations.Select(participation => participation.ContactId))
            .Distinct(StringComparer.Ordinal)
            .Where(contactId => !existingContactIds.Contains(contactId))
            .OrderBy(contactId => contactId, StringComparer.Ordinal)
            .ToArray();

        if (missingContactIds.Length > 0)
        {
            string missingSample = string.Join(", ", missingContactIds.Take(10));
            throw new InvalidOperationException(
                $"Cannot persist interactions because {missingContactIds.Length} participation "
                + "contact ids are missing from the derived database. "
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
