using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw calendar events into derived interactions and participations.
/// </summary>
public sealed class EventInteractionConverter(IContactManager contactManager)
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

            // Start with organizer and attendee identities because conversion should rely only on explicit participant rows.
            var resolvedParticipantIdentities = new Dictionary<string, ContactIdentityEntity>(StringComparer.OrdinalIgnoreCase);

            var organizerIdentity = await contactManager.GetOrCreateInteractionParticipantIdentityAsync(
                calendarEvent.OrganizerAddress,
                calendarEvent.OrganizerName,
                DataSourceKind.CalendarEvent,
                DataSourceMethod.Deterministic,
                cancellationToken);

            if (organizerIdentity is not null)
            {
                resolvedParticipantIdentities[organizerIdentity.Id] = organizerIdentity;
            }

            foreach (var attendee in calendarEvent.Attendees.OrderBy(attendee => attendee.Ordinal))
            {
                var attendeeIdentity = await contactManager.GetOrCreateInteractionParticipantIdentityAsync(
                    attendee.Address,
                    attendee.DisplayName,
                    DataSourceKind.CalendarEvent,
                    DataSourceMethod.Deterministic,
                    cancellationToken);

                if (attendeeIdentity is null)
                {
                    continue;
                }

                resolvedParticipantIdentities[attendeeIdentity.Id] = attendeeIdentity;
            }

            if (resolvedParticipantIdentities.Count == 0)
            {
                continue;
            }

            // Persist only events with at least one resolved participant so the collated graph stays person-centered.
            string description = calendarEvent.Subject is null ? "Event" : $"Event '{calendarEvent.Subject}'";
            string interactionId = Guid.NewGuid().ToString("D");
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    Type = InteractionType.CalendarEvent,
                    Title = calendarEvent.Subject,
                    Description = description,
                    Summary = null,
                    IsConfidential = false,
                    IsIrrelevant = false,
                    StartedAtUtc = calendarEvent.StartAtUtc,
                    EndedAtUtc = calendarEvent.EndAtUtc,
                    NeedsEnrichment = true,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.CalendarEvent,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Built deterministically from a calendar event.",
                    SourceReference = $"EventId={calendarEvent.EventId}",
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
}
