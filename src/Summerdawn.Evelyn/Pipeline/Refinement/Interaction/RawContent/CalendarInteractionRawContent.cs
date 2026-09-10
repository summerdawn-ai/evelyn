using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the raw calendar event loaded for one calendar interaction.
/// </summary>
/// <param name="CalendarEvent">The raw calendar event row, when one exists.</param>
/// <param name="UserIdentityHelper">The configured user identity helper.</param>
public sealed record CalendarInteractionRawContent(MicrosoftEventRecord? CalendarEvent, IUserIdentityHelper UserIdentityHelper) : InteractionRawContent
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
                AddParticipant(participants, seen, UserIdentityHelper, CalendarEvent.OrganizerAddress, CalendarEvent.OrganizerName, null);
            }

            foreach (var attendee in CalendarEvent?.Attendees ?? [])
            {
                AddParticipant(participants, seen, UserIdentityHelper, attendee.Address, attendee.DisplayName, null);
            }

            return participants;
        }
    }
}
