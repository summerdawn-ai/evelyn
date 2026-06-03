using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts raw calendar events into derived interactions and participations.
/// </summary>
public sealed class EventInteractionConverter(IContactManager contactManager)
{
    /// <summary>
    /// Converts the supplied calendar events into derived interaction records.
    /// </summary>
    /// <param name="events">The calendar events to convert.</param>
    /// <param name="attendees">The calendar attendees to convert.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created interaction records together with their participations.</returns>
    public async Task<IReadOnlyList<InteractionRecordWithParticipations>> ConvertAsync(
        IReadOnlyCollection<RawCalendarEventRecord> events,
        IReadOnlyCollection<RawCalendarAttendeeRecord> attendees,
        CancellationToken cancellationToken = default)
    {
        var attendeesByEvent = attendees
            .GroupBy(attendee => attendee.EventId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<RawCalendarAttendeeRecord>)group.OrderBy(attendee => attendee.Ordinal).ToArray(),
                StringComparer.Ordinal);

        var results = new List<InteractionRecordWithParticipations>();

        foreach (var calendarEvent in events.OrderBy(calendarEvent => calendarEvent.StartAtUtc, StringComparer.OrdinalIgnoreCase))
        {
            if (calendarEvent.IsCancelled)
            {
                continue;
            }

            var resolvedContacts = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);

            var organizerResolution = await contactManager.ResolveOrCreateAsync(
                calendarEvent.OrganizerAddress,
                calendarEvent.OrganizerName,
                allowCreate: false,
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

            string description = calendarEvent.Subject is null ? "Event" : $"Event '{calendarEvent.Subject}'";
            var now = DateTimeOffset.UtcNow;
            var interaction = InteractionRecord.Create(
                DerivedProcessingStates.Collated,
                "CalendarEvent",
                calendarEvent.Subject,
                description,
                null,
                false,
                false,
                calendarEvent.StartAtUtc,
                calendarEvent.EndAtUtc,
                ConvertHeuristics.BestNonEmpty(calendarEvent.LocationDisplayName),
                $"CalendarEvent:EventId={calendarEvent.EventId}",
                now);

            var participationRows = resolvedContacts.Values
                .Select(
                    resolution => ParticipationRecord.Create(
                        interaction.Id,
                        resolution.Contact.Id,
                        "Participant",
                        "Deterministic",
                        resolution.Confidence,
                        resolution.Evidence,
                        now))
                .ToArray();

            results.Add(InteractionRecordWithParticipations.Create(interaction, participationRows));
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

        string subjectText = ConvertHeuristics.NormalizeText(subject);
        var found = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, contactId) in index.FullNameIndex)
        {
            if (key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2)
            {
                continue;
            }

            if ($" {subjectText} ".Contains($" {key} ", StringComparison.OrdinalIgnoreCase) &&
                !ConvertHeuristics.IsSelf(displayName: key))
            {
                var contact = index.ContactsById[contactId];
                found[contactId] = new ContactResolutionResult(contact, 0.82, $"Calendar subject contains full name '{key}'.", false);
            }
        }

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
            if (index.FullNameIndex.TryGetValue(phrase, out string? contactId) &&
                !ConvertHeuristics.IsSelf(displayName: phrase))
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
                    new ContactResolutionResult(index.ContactsById[firstNameContactId], 0.62, $"Calendar subject parsed unique first name '{firstName}'.", false));
            }
        }

        return found.Values.ToArray();
    }

    /// <summary>
    /// Keeps the highest-confidence event participation match for each contact.
    /// </summary>
    private static void UpsertBestResolution(
        IDictionary<string, ContactResolutionResult> resolvedContacts,
        ContactResolutionResult candidate)
    {
        if (!resolvedContacts.TryGetValue(candidate.Contact.Id, out var current) ||
            candidate.Confidence > current.Confidence)
        {
            resolvedContacts[candidate.Contact.Id] = candidate;
        }
    }
}
