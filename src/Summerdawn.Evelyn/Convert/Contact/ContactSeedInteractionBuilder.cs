using System.Globalization;

using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Builds deterministic seed interactions from converted contacts and their source identities.
/// </summary>
public sealed class ContactSeedInteractionBuilder
{
    /// <summary>
    /// Builds contact seed interactions for the supplied converted contacts.
    /// </summary>
    /// <param name="contacts">The converted contacts.</param>
    /// <returns>The synthetic interactions that record each contact source identity.</returns>
    public IReadOnlyList<InteractionEntity> Build(IReadOnlyCollection<ConvertedContact> contacts)
    {
        var interactions = new List<InteractionEntity>();

        foreach (var contact in contacts.OrderBy(item => item.Contact.Id, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var identity in contact.Identities
                .Where(identity => identity.Identity.Kind is "OutlookContactId" or "LinkedInProfileUrl")
                .OrderBy(identity => identity.Identity.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(identity => identity.Identity.Value, StringComparer.Ordinal))
            {
                interactions.Add(CreateInteraction(contact.Contact, identity));
            }
        }

        return interactions;
    }

    /// <summary>
    /// Creates the synthetic seed interaction that records how a contact first entered the graph.
    /// </summary>
    private static InteractionEntity CreateInteraction(ContactEntity contact, ConvertedContactIdentity identity)
    {
        string type;
        string description;
        string sourceReference;

        switch (identity.Identity.Kind)
        {
            case "OutlookContactId":
                type = "OutlookContactCreated";
                description = "Outlook contact created";
                sourceReference = $"OutlookContact:ContactId={identity.Identity.Value}";
                break;

            case "LinkedInProfileUrl":
                type = "LinkedInConnectionCreated";
                description = "LinkedIn connection accepted";
                sourceReference = $"LinkedInConnection:ProfileUrl={identity.Identity.Value}";
                break;

            default:
                throw new InvalidOperationException(
                    $"Unsupported contact seed identity kind: {identity.Identity.Kind}");
        }

        string timestamp = identity.SourceObservedUtc;
        string persistedUtc = FormatUtc(DateTimeOffset.UtcNow);
        string interactionId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

        return new InteractionEntity
        {
            Id = interactionId,
            ProcessingState = DerivedProcessingStates.Collated,
            Type = type,
            Title = description,
            Description = description,
            Summary = null,
            IsConfidential = false,
            IsIrrelevant = false,
            StartedAtUtc = timestamp,
            EndedAtUtc = timestamp,
            LocationText = null,
            SourceReference = sourceReference,
            CreatedUtc = persistedUtc,
            LastUpdatedUtc = persistedUtc,
            Participations =
            [
                new ParticipationEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    InteractionId = interactionId,
                    ContactId = contact.Id,
                    LinkKind = "Participant",
                    SourceMethod = "Deterministic",
                    Confidence = 1.0,
                    Evidence = $"Seed interaction for {type}.",
                    CreatedUtc = persistedUtc,
                    LastUpdatedUtc = persistedUtc,
                },
            ],
        };
    }

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
