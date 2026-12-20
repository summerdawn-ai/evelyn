using System.Text;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Builds prompts and participants for calendar-event enrichment.
/// </summary>
internal sealed class EventInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for a calendar event.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw calendar source material for the interaction.</param>
    /// <returns>The compact prompt text sent to the privacy and importance filters.</returns>
    public string BuildFilterPrompt(InteractionEntity interaction, CalendarInteractionRawContent rawContent)
    {
        var calendarEvent = rawContent.CalendarEvent;
        string[] existingParticipantNames = InteractionPromptHelper.GetExistingParticipantNames(interaction);
        var builder = new StringBuilder();
        builder.AppendSection("Interaction");
        builder.AppendLine($"Interaction type: {InteractionPromptHelper.FormatInteractionType(interaction.Type)}");
        builder.AppendLine($"Date range: {InteractionPromptHelper.FormatDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc)}");

        builder.AppendIfPresent("Title", interaction.Title);
        builder.AppendIfPresent("Description", interaction.Description);

        string[] participantNames = rawContent.ParticipantCandidates
            .Select(participant => participant.Name)
            .Concat(existingParticipantNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        builder.AppendList("Participant names", participantNames);
        if (participantNames.Length > 0)
        {
            builder.AppendLine($"Participant count: {participantNames.Length}");
        }

        builder.AppendSection("Calendar Event");
        if (calendarEvent is null)
        {
            builder.AppendLine("Unavailable.");
        }
        else
        {
            builder.AppendIfPresent("Subject", calendarEvent.Subject);
            builder.AppendIfPresent("Location", calendarEvent.LocationDisplayName);

            string preview = calendarEvent.BodyText ?? calendarEvent.BodyPreview ?? string.Empty;
            builder.AppendLine(string.IsNullOrWhiteSpace(preview)
                ? "Notes preview: Unavailable."
                : $"Notes preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}");
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the enrichment prompt for a calendar event.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw calendar source material for the interaction.</param>
    /// <returns>The richer prompt text sent to the interaction enrichment agent.</returns>
    public string BuildEnrichmentPrompt(InteractionEntity interaction, CalendarInteractionRawContent rawContent)
    {
        var calendarEvent = rawContent.CalendarEvent;
        var rawParticipants = rawContent.ParticipantCandidates;
        string[] existingParticipantNames = InteractionPromptHelper.GetExistingParticipantNames(interaction);
        string?[] promptNames = existingParticipantNames.Concat(rawParticipants.Select(participant => participant.Name)).ToArray();
        var displayNameMap = InteractionPromptHelper.BuildDisplayNameMap(promptNames);
        string[] fullParticipantNames = existingParticipantNames
            .Concat(rawParticipants.Select(participant => participant.Name))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string[] displayParticipants = existingParticipantNames
            .Concat(rawParticipants.Select(participant => participant.Name))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => InteractionPromptHelper.PreferredDisplayName(name, displayNameMap))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var builder = new StringBuilder();
        builder.AppendSection("Interaction");
        builder.AppendLine($"Interaction type: {InteractionPromptHelper.FormatInteractionType(interaction.Type)}");
        builder.AppendList("Participant names", displayParticipants);
        if (displayParticipants.Length == 1)
        {
            builder.AppendLine($"Primary counterpart: {displayParticipants[0]}");
        }

        builder.AppendList("Participant full names", fullParticipantNames);
        builder.AppendLine($"Date range: {InteractionPromptHelper.FormatDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc)}");
        builder.AppendIfPresent("Conversion description", interaction.Description);

        builder.AppendLine("Name preference: Use first names in the summary unless a surname is required to avoid confusion.");
        builder.AppendLine(
            "Suggested mentions: Suggest only additional people who are not already listed in the participants, participant full names, or attendees. Use the most identifiable full human name available from the source.");

        builder.AppendSection("Calendar Event");
        if (calendarEvent is null)
        {
            builder.AppendLine("Unavailable.");
        }
        else
        {
            string organizer = InteractionPromptHelper.PreferredDisplayName(calendarEvent.OrganizerName, displayNameMap);
            string[] attendees = (calendarEvent.Attendees ?? [])
                .Select(attendee => InteractionPromptHelper.PreferredDisplayName(attendee.DisplayName, displayNameMap))
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (attendees.Length > 0)
            {
                builder.AppendLine($"User role: {(calendarEvent.IsOrganizer ? "organizer" : "invitee")}");
                builder.AppendLine($"Organizer: {(organizer.Length == 0 ? "Unavailable." : organizer)}");
            }

            builder.AppendIfPresent("Title", calendarEvent.Subject);

            string? location = NormalizeWhitespace(calendarEvent.LocationDisplayName);
            if (!string.IsNullOrWhiteSpace(location))
            {
                builder.AppendLine($"Location: {location}");
            }

            if (attendees.Length == 0 && calendarEvent.Attendees is not { Count: 0 })
            {
                builder.AppendLine("Attendee names: Unavailable.");
            }
            else
            {
                builder.AppendList("Attendee names", attendees);
            }

            string bodyWindow = InteractionPromptHelper.BuildCalendarBodyWindow(calendarEvent.BodyText);
            if (bodyWindow.Length > 0)
            {
                builder.AppendLine($"Body: {bodyWindow}");
            }
        }

        InteractionPromptHelper.AppendPreviousEnrichment(builder, interaction);
        return builder.ToString().TrimEnd();
    }
}
