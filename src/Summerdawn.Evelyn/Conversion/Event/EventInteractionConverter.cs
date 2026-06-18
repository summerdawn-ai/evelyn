using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw calendar events into derived interactions and participations.
/// </summary>
public sealed class EventInteractionConverter(IContactManager contactManager, ContactComparer comparer, EvelynDerivedDbContext dbContext)
{
    /// <summary>
    /// Converts calendar events into interactions by resolving organizer and attendee contacts first, then falling back to subject heuristics when needed.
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

            // Start with organizer and attendee identities because explicit participant rows are stronger than subject heuristics.
            var resolvedContacts = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);

            var organizerResolution = await contactManager.ResolveOrCreateAsync(
                calendarEvent.OrganizerAddress, calendarEvent.OrganizerName, null, DataSourceKind.CalendarEvent, DataSourceMethod.Deterministic, allowCreate: false,
                cancellationToken: cancellationToken);

            if (organizerResolution is not null)
            {
                resolvedContacts[organizerResolution.Contact.Id] = organizerResolution;
            }

            foreach (var attendee in calendarEvent.Attendees.OrderBy(attendee => attendee.Ordinal))
            {
                var attendeeResolution = await contactManager.ResolveOrCreateAsync(
                    attendee.Address,
                    attendee.DisplayName,
                    null,
                    DataSourceKind.CalendarEvent,
                    DataSourceMethod.Deterministic,
                    allowCreate: false,
                    cancellationToken: cancellationToken);

                if (attendeeResolution is null)
                {
                    continue;
                }

                UpsertBestResolution(resolvedContacts, attendeeResolution);
            }

            if (resolvedContacts.Count == 0)
            {
                // Fall back to subject parsing only when the explicit attendee graph resolved nobody.
                foreach (var subjectResolution in await comparer.MatchContactsFromSubjectAsync(dbContext, calendarEvent.Subject, cancellationToken))
                {
                    resolvedContacts[subjectResolution.Contact.Id] = subjectResolution;
                }
            }

            if (resolvedContacts.Count == 0)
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
                    Participations = resolvedContacts.Values
                        .Select(
                            resolution => new ParticipationEntity
                            {
                                Id = Guid.NewGuid().ToString("D"),
                                InteractionId = interactionId,
                                ContactId = resolution.Contact.Id,
                                SourceMethod = DataSourceMethod.Deterministic,
                                SourceKind = DataSourceKind.CalendarEvent,
                                SourceConfidence = resolution.Confidence,
                                SourceEvidence = resolution.Evidence,
                            })
                        .ToArray(),
                });
        }

        return results;
    }
    /// <summary>
    /// Keeps the highest-confidence event participation match for each contact.
    /// </summary>
    private static void UpsertBestResolution(IDictionary<string, ContactResolutionResult> resolvedContacts, ContactResolutionResult candidate)
    {
        if (!resolvedContacts.TryGetValue(candidate.Contact.Id, out var current) || candidate.Confidence > current.Confidence)
        {
            resolvedContacts[candidate.Contact.Id] = candidate;
        }
    }
}
