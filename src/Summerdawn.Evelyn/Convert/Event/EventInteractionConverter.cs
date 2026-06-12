using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts raw calendar events into derived interactions and participations.
/// </summary>
public sealed class EventInteractionConverter(IContactManager contactManager)
{
    /// <summary>
    /// Converts calendar events into interactions by resolving organizer and attendee contacts first, then falling back to subject heuristics when needed.
    /// </summary>
    /// <param name="events">The calendar events to convert.</param>
    /// <param name="attendees">The calendar attendees to convert.</param>
    /// <param name="cancellationToken">Cancels interaction conversion.</param>
    /// <returns>The derived interactions with their deterministic participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(IReadOnlyCollection<RawCalendarEventRecord> events, IReadOnlyCollection<RawCalendarAttendeeRecord> attendees, CancellationToken cancellationToken = default)
    {
        // Group attendees once so each event can resolve its participant list without repeated filtering.
        var attendeesByEvent = attendees
            .GroupBy(attendee => attendee.EventId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RawCalendarAttendeeRecord>)group.OrderBy(attendee => attendee.Ordinal).ToArray(),
                StringComparer.Ordinal);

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

            if (attendeesByEvent.TryGetValue(calendarEvent.EventId, out var eventAttendees))
            {
                foreach (var attendee in eventAttendees)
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
            }

            if (resolvedContacts.Count == 0)
            {
                // Fall back to subject parsing only when the explicit attendee graph resolved nobody.
                var index = await contactManager.GetLookupIndexAsync(cancellationToken);
                foreach (var subjectResolution in MatchContactsFromSubject(calendarEvent.Subject, index))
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
                    ProcessingState = ProcessingState.Collated,
                    Type = InteractionType.CalendarEvent,
                    Title = calendarEvent.Subject,
                    Description = description,
                    Summary = null,
                    IsConfidential = false,
                    IsIrrelevant = false,
                    StartedAtUtc = calendarEvent.StartAtUtc,
                    EndedAtUtc = calendarEvent.EndAtUtc,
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
    /// Falls back to subject-line parsing to recover likely participants when no organizer or attendee resolved.
    /// </summary>
    private static IReadOnlyList<ContactResolutionResult> MatchContactsFromSubject(string? subject, ContactLookupIndex index)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return [];
        }

        // First try exact full-name phrases before dropping to looser meeting-title heuristics.
        string subjectText = ConvertHeuristics.NormalizeText(subject);
        var found = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, contactId) in index.FullNameIndex)
        {
            if (key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2)
            {
                continue;
            }

            if ($" {subjectText} ".Contains($" {key} ", StringComparison.OrdinalIgnoreCase) && !ConvertHeuristics.IsSelf(displayName: key))
            {
                var contact = index.ContactsById[contactId];
                found[contactId] = new ContactResolutionResult(contact, 0.82, $"Calendar subject contains full name '{key}'.", false);
            }
        }

        // Then try the smaller set of patterns that often expose participant names inside meeting titles.
        var patterns = new List<string>();
        var matchWith = Regex.Match(subjectText, @"\bwith\s+(.+)$", RegexOptions.IgnoreCase);
        if (matchWith.Success)
        {
            patterns.Add(matchWith.Groups[1].Value);
        }

        foreach (string separator in new[] { " + ", " - ", " & " })
        {
            if (subjectText.Contains(separator, StringComparison.Ordinal))
            {
                patterns.AddRange(subjectText.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
        }

        foreach (string pattern in patterns)
        {
            string[] tokens = pattern
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !ConvertHeuristics.NameStopwords.Contains(token))
                .ToArray();

            if (tokens.Length == 0)
            {
                continue;
            }

            string phrase = string.Join(" ", tokens.Take(4));
            if (index.FullNameIndex.TryGetValue(phrase, out string? contactId) && !ConvertHeuristics.IsSelf(displayName: phrase))
            {
                found.TryAdd(
                    contactId,
                    new ContactResolutionResult(index.ContactsById[contactId], 0.78, $"Calendar subject parsed full-name phrase '{phrase}'.", false));
                continue;
            }

            string firstName = tokens[0];
            if (firstName.Length >= 3 &&
                index.FirstNameIndex.TryGetValue(firstName, out string? firstNameContactId) &&
                !ConvertHeuristics.IsSelf(displayName: firstName))
            {
                found.TryAdd(
                    firstNameContactId,
                    new ContactResolutionResult(
                        index.ContactsById[firstNameContactId], 0.62,
                        $"Calendar subject parsed unique first name '{firstName}'.", false));
            }
        }

        return found.Values.ToArray();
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
