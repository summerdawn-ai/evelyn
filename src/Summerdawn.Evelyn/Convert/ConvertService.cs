using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Coordinates the end-to-end stage-two conversion phase.
/// </summary>
public sealed class ConvertService(
    IEvelynCleanRepository cleanRepository,
    IEvelynDerivedRepository derivedRepository,
    ContactConverter contactConverter,
    ContactSeedInteractionBuilder contactSeedInteractionBuilder,
    EmailConversationSplitter emailConversationSplitter,
    EmailInteractionConverter emailInteractionConverter,
    LinkedInConversationSplitter linkedInConversationSplitter,
    LinkedInInteractionConverter linkedInInteractionConverter,
    EventInteractionConverter eventInteractionConverter,
    IContactManager contactManager,
    IOptions<EvelynOptions> options,
    ILogger<ConvertService> logger)
{
    /// <summary>
    /// Runs the conversion phase.
    /// </summary>
    /// <param name="rawDatabasePath">The raw database path to convert from.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public async Task<ConvertRunResult> RunAsync(
        string? rawDatabasePath = null,
        CancellationToken cancellationToken = default)
    {
        string effectiveRawDatabasePath = rawDatabasePath ?? options.Value.Enrichment.RawDatabasePath;
        logger.LogInformation("Starting stage-two conversion from raw database {RawDatabasePath}", effectiveRawDatabasePath);

        await derivedRepository.CreateAsync(cancellationToken);
        await derivedRepository.MigrateAsync(cancellationToken);
        await derivedRepository.ResetAsync(cancellationToken);

        var snapshot = await cleanRepository.LoadRawEnrichmentSnapshotAsync(
            effectiveRawDatabasePath,
            cancellationToken);

        var convertedContacts = contactConverter.Convert(snapshot.Contacts, snapshot.LinkedInConnections);
        var contactSeedInteractions = contactSeedInteractionBuilder.Build(convertedContacts);
        await derivedRepository.AddContactGraphsAsync(convertedContacts, cancellationToken);
        await contactManager.InitializeAsync(cancellationToken);

        var emailInteractions = await emailInteractionConverter.ConvertAsync(
            emailConversationSplitter.Split(snapshot.EmailMessages),
            snapshot.EmailParticipants,
            cancellationToken);

        var linkedInInteractions = await linkedInInteractionConverter.ConvertAsync(
            linkedInConversationSplitter.Split(snapshot.LinkedInMessages),
            cancellationToken);

        var eventInteractions = await eventInteractionConverter.ConvertAsync(
            snapshot.CalendarEvents,
            snapshot.CalendarAttendees,
            cancellationToken);

        InteractionRecordWithParticipations[] allInteractions =
        [
            .. contactSeedInteractions,
            .. emailInteractions,
            .. linkedInInteractions,
            .. eventInteractions,
        ];

        await EnsureParticipationContactsExistAsync(allInteractions, cancellationToken);
        await derivedRepository.AddInteractionsAsync(allInteractions, cancellationToken);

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
        logger.LogInformation(
            "Finished stage-two conversion with {ContactCount} contacts, {InteractionCount} interactions, and {ContactIdentityCount} identities",
            stats["contacts_total"],
            allInteractions.Length,
            contactIdentityCount);

        return new ConvertRunResult(
            stats["contacts_total"],
            contactIdentityCount,
            allInteractions.Length,
            stats);
    }

    /// <summary>
    /// Loads the persisted derived-contact count for run statistics.
    /// </summary>
    private async Task<int> CountContactsAsync(CancellationToken cancellationToken)
    {
        var contacts = await derivedRepository.LoadContactsAsync(cancellationToken);
        return contacts.Count;
    }

    /// <summary>
    /// Loads the persisted derived contact-identity count for run statistics.
    /// </summary>
    private async Task<int> CountContactIdentitiesAsync(CancellationToken cancellationToken)
    {
        var identities = await derivedRepository.LoadContactIdentitiesAsync(cancellationToken);
        return identities.Count;
    }

    /// <summary>
    /// Verifies that every participation row points at a contact graph already staged for persistence.
    /// </summary>
    private async Task EnsureParticipationContactsExistAsync(
        IReadOnlyCollection<InteractionRecordWithParticipations> interactions,
        CancellationToken cancellationToken)
    {
        var contacts = await derivedRepository.LoadContactsAsync(cancellationToken);
        var existingContactIds = contacts
            .Select(contact => contact.Id)
            .ToHashSet(StringComparer.Ordinal);

        string[] missingContactIds = interactions
            .SelectMany(interaction => interaction.Participations.Select(participation => participation.ContactId))
            .Distinct(StringComparer.Ordinal)
            .Where(contactId => !existingContactIds.Contains(contactId))
            .OrderBy(contactId => contactId, StringComparer.Ordinal)
            .ToArray();

        if (missingContactIds.Length > 0)
        {
            throw new InvalidOperationException(
                $"Cannot persist interactions because {missingContactIds.Length} participation contact id(s) are missing from the derived database. Sample: {string.Join(", ", missingContactIds.Take(10))}");
        }
    }
}
