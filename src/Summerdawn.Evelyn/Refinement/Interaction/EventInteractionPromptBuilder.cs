using System.Text;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds prompts and participants for calendar-event enrichment.
/// </summary>
public sealed class EventInteractionPromptBuilder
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
        string[] linkedContactNames = InteractionPromptHelper.GetLinkedContactNames(interaction);
        var builder = new StringBuilder();
        builder.AppendLine($"Interaction type: {InteractionPromptHelper.FormatInteractionType(interaction.Type)}");
        builder.AppendLine($"Date range: {InteractionPromptHelper.FormatDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc)}");

        if (!string.IsNullOrWhiteSpace(interaction.Title))
        {
            builder.AppendLine($"Title: {interaction.Title}");
        }

        if (!string.IsNullOrWhiteSpace(interaction.Description))
        {
            builder.AppendLine($"Description: {interaction.Description}");
        }

        string[] participantNames = rawContent.ParticipantCandidates
            .Select(participant => participant.Name)
            .Concat(linkedContactNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (participantNames.Length > 0)
        {
            builder.AppendLine($"Participants: {string.Join(", ", participantNames)}");
            builder.AppendLine($"Participant count: {participantNames.Length}");
        }

        if (calendarEvent is not null)
        {
            if (!string.IsNullOrWhiteSpace(calendarEvent.Subject))
            {
                builder.AppendLine($"Subject: {calendarEvent.Subject}");
            }

            if (!string.IsNullOrWhiteSpace(calendarEvent.LocationDisplayName))
            {
                builder.AppendLine($"Location: {calendarEvent.LocationDisplayName}");
            }

            string preview = ConversionHeuristics.BestNonEmpty(calendarEvent.BodyPreview, calendarEvent.BodyContent) ?? string.Empty;
            if (preview.Length > 0)
            {
                builder.AppendLine($"Notes preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}");
            }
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
        string[] linkedContactNames = InteractionPromptHelper.GetLinkedContactNames(interaction);
        string?[] promptNames = linkedContactNames.Concat(rawParticipants.Select(participant => participant.Name)).ToArray();
        var displayNameMap = InteractionPromptHelper.BuildDisplayNameMap(promptNames);
        string[] fullParticipantNames = linkedContactNames
            .Concat(rawParticipants.Select(participant => participant.Name))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string[] displayParticipants = linkedContactNames
            .Concat(rawParticipants.Select(participant => participant.Name))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => InteractionPromptHelper.PreferredDisplayName(name, displayNameMap))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var builder = new StringBuilder();
        builder.AppendLine($"Interaction type: {InteractionPromptHelper.FormatInteractionType(interaction.Type)}");
        if (displayParticipants.Length > 0)
        {
            builder.AppendLine($"Participants: {string.Join(", ", displayParticipants)}");
            if (displayParticipants.Length == 1)
            {
                builder.AppendLine($"Primary counterpart: {displayParticipants[0]}");
            }
        }

        if (fullParticipantNames.Length > 0)
        {
            builder.AppendLine($"Participant full names: {string.Join(", ", fullParticipantNames)}");
        }

        builder.AppendLine($"Date range: {InteractionPromptHelper.FormatDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc)}");
        if (!string.IsNullOrWhiteSpace(interaction.Description))
        {
            builder.AppendLine($"Existing description: {interaction.Description}");
        }

        builder.AppendLine("Name preference: Use first names in the summary unless a surname is required to avoid confusion.");
        builder.AppendLine(
            "Suggested contacts: Suggest only additional people who are not already listed in the participants, participant full names, or attendees. Use the most identifiable full human name available from the source.");

        if (calendarEvent is not null)
        {
            string organizer = InteractionPromptHelper.PreferredDisplayName(calendarEvent.OrganizerName, displayNameMap);
            string? userRole = InteractionPromptHelper.InferCalendarUserRole(calendarEvent.OrganizerName, linkedContactNames);
            if (userRole is not null)
            {
                builder.AppendLine($"User role: {userRole}");
            }

            if (organizer.Length > 0)
            {
                builder.AppendLine($"Organizer: {organizer}");
            }

            if (!string.IsNullOrWhiteSpace(calendarEvent.Subject))
            {
                builder.AppendLine($"Title: {calendarEvent.Subject}");
            }

            string? location = ConversionHeuristics.BestNonEmpty(calendarEvent.LocationDisplayName);
            if (!string.IsNullOrWhiteSpace(location))
            {
                builder.AppendLine($"Location: {location}");
            }

            string[] attendees = (calendarEvent.Attendees ?? [])
                .Select(attendee => InteractionPromptHelper.PreferredDisplayName(attendee.DisplayName, displayNameMap))
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (attendees.Length > 0)
            {
                builder.AppendLine($"Attendees: {string.Join(", ", attendees)}");
            }

            string preview = (calendarEvent.BodyPreview ?? calendarEvent.BodyContent ?? string.Empty).Trim();
            if (preview.Length > 0)
            {
                builder.AppendLine($"Preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}");
            }
        }

        return builder.ToString().TrimEnd();
    }
}
