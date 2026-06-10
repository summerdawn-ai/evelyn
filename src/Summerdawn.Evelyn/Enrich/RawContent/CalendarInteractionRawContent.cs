using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the raw calendar event and attendees loaded for one calendar interaction.
/// </summary>
/// <param name="CalendarEvent">The raw calendar event row, when one exists.</param>
/// <param name="Attendees">The raw attendee rows for the event.</param>
public sealed record CalendarInteractionRawContent(
    RawCalendarEventRecord? CalendarEvent,
    IReadOnlyList<RawCalendarAttendeeRecord> Attendees) : InteractionRawContent
{
    /// <inheritdoc />
    public override IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> ParticipantCandidates
    {
        get
        {
            var participants = new List<(string? Address, string? Name, string? LinkedInProfileUrl)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (CalendarEvent is not null)
            {
                AddParticipant(participants, seen, CalendarEvent.OrganizerAddress, CalendarEvent.OrganizerName, null);
            }

            foreach (var attendee in Attendees)
            {
                AddParticipant(participants, seen, attendee.Address, attendee.DisplayName, null);
            }

            return participants;
        }
    }
}
