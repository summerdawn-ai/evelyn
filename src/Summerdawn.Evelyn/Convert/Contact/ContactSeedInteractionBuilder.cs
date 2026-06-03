using Summerdawn.Evelyn.Database.Derived;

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
    /// <returns>The seed interactions.</returns>
    public IReadOnlyList<InteractionRecordWithParticipations> Build(
        IReadOnlyCollection<ContactRecordWithIdentities> contacts)
    {
        var interactions = new List<InteractionRecordWithParticipations>();

        foreach (var contact in contacts.OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var identity in contact.Identities
                .Where(identity => identity.Kind is "OutlookContactId" or "LinkedInProfileUrl")
                .OrderBy(identity => identity.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(identity => identity.Value, StringComparer.Ordinal))
            {
                interactions.Add(CreateInteraction(contact, identity));
            }
        }

        return interactions;
    }

    /// <summary>
    /// Creates the synthetic seed interaction that records how a contact first entered the graph.
    /// </summary>
    private static InteractionRecordWithParticipations CreateInteraction(
        ContactRecord contact,
        ContactIdentityRecord identity)
    {
        string type;
        string description;
        string sourceReference;

        switch (identity.Kind)
        {
            case "OutlookContactId":
                type = "OutlookContactCreated";
                description = "Outlook contact created";
                sourceReference = $"OutlookContact:ContactId={identity.Value}";
                break;

            case "LinkedInProfileUrl":
                type = "LinkedInConnectionCreated";
                description = "LinkedIn connection accepted";
                sourceReference = $"LinkedInConnection:ProfileUrl={identity.Value}";
                break;

            default:
                throw new InvalidOperationException($"Unsupported contact seed identity kind: {identity.Kind}");
        }

        string timestamp = identity.CreatedAtUtc;
        var now = ConvertHeuristics.ParseUtcish(timestamp) ?? DateTimeOffset.UtcNow;
        var interaction = InteractionRecord.Create(
            DerivedProcessingStates.Collated,
            type,
            description,
            description,
            null,
            false,
            false,
            timestamp,
            timestamp,
            null,
            sourceReference,
            now);

        ParticipationRecord[] participations =
        [
            ParticipationRecord.Create(
                interaction.Id,
                contact.Id,
                "Participant",
                "Deterministic",
                1.0,
                $"Seed interaction for {type}.",
                now),
        ];

        return InteractionRecordWithParticipations.Create(interaction, participations);
    }
}
