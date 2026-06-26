using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw calendar events into derived interactions and participations.
/// </summary>
public sealed class CalendarEventConversionProcessor(IContactManager contactManager, IInteractionFilter interactionFilter)
{
    /// <summary>
    /// Converts calendar events into interactions by resolving organizer and attendee contacts first.
    /// </summary>
    /// <param name="events">The calendar events to convert.</param>
    /// <param name="cancellationToken">Cancels interaction conversion.</param>
    /// <returns>The derived interactions with their deterministic participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(IReadOnlyCollection<CalendarEventRecord> events, CancellationToken cancellationToken = default)
    {
        var results = new List<InteractionEntity>();

        foreach (var calendarEvent in events.OrderBy(calendarEvent => calendarEvent.StartAtUtc, StringComparer.OrdinalIgnoreCase))
        {
            if (calendarEvent.IsCancelled)
            {
                continue;
            }

            // Conversion still resolves explicit participants when it can, because that deterministic evidence is stronger than any later inference.
            // But the interaction itself is always kept, even when nobody resolves yet, so enrichment can still decide whether the event matters.
            var resolvedParticipantIdentities = new Dictionary<string, ContactIdentityEntity>(StringComparer.OrdinalIgnoreCase);
            var candidate = BuildCandidate(calendarEvent);

            foreach (var participant in interactionFilter.GetMeaningfulParticipants(candidate))
            {
                var attendeeIdentity = await contactManager.GetOrCreateInteractionParticipantIdentityAsync(
                    participant.Address,
                    participant.Name,
                    DataSourceKind.CalendarEvent,
                    DataSourceMethod.Deterministic,
                    cancellationToken);

                if (attendeeIdentity is null)
                {
                    continue;
                }

                resolvedParticipantIdentities[attendeeIdentity.Id] = attendeeIdentity;
            }

            // Do not filter here. Privacy/importance filtering belongs to refinement, where the agent can inspect richer context.
            // Calendar events use the Graph change key as their only freshness token; timestamps are payload facts, not conversion version markers.
            string description = calendarEvent.Subject is null ? "Event" : $"Event '{calendarEvent.Subject}'";
            string interactionId = Guid.NewGuid().ToString("D");
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    Type = InteractionType.CalendarEvent,
                    Title = calendarEvent.Subject,
                    Description = description,
                    StartedAtUtc = DateTime.ParseNullableAsUtc(calendarEvent.StartAtUtc),
                    EndedAtUtc = DateTime.ParseNullableAsUtc(calendarEvent.EndAtUtc),
                    NeedsEnrichment = true,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.CalendarEvent,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Built deterministically from a calendar event.",
                    SourceReference = SourceReferenceCodec.CalendarEvent(calendarEvent.EventId),
                    SourceVersion = calendarEvent.ChangeKey,
                    Participations = resolvedParticipantIdentities.Values
                        .Select(
                            identity => new ParticipationEntity
                            {
                                Id = Guid.NewGuid().ToString("D"),
                                InteractionId = interactionId,
                                ContactIdentityId = identity.Id,
                                SourceMethod = DataSourceMethod.Deterministic,
                                SourceKind = DataSourceKind.CalendarEvent,
                                SourceConfidence = 1.0,
                                SourceEvidence = identity.SourceEvidence,
                            })
                        .ToArray(),
                });
        }

        return results;
    }

    /// <summary>
    /// Builds the provider-neutral candidate inspected by deterministic conversion filters.
    /// </summary>
    private static InteractionFilterCandidate BuildCandidate(CalendarEventRecord calendarEvent)
    {
        var participants = new List<InteractionFilterParticipant>
        {
            new(calendarEvent.OrganizerAddress, calendarEvent.OrganizerName, null, true, 0),
        };

        participants.AddRange(
            calendarEvent.Attendees
                .OrderBy(attendee => attendee.Ordinal)
                .Select(attendee => new InteractionFilterParticipant(attendee.Address, attendee.DisplayName, null, false, attendee.Ordinal + 1)));

        string description = calendarEvent.Subject is null ? "Event" : $"Event '{calendarEvent.Subject}'";
        return new InteractionFilterCandidate(InteractionType.CalendarEvent, DataSourceKind.CalendarEvent, calendarEvent.Subject, description, participants);
    }
}
