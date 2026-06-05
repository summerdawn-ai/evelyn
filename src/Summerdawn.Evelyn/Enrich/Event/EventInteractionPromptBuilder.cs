using System.Text;

using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Builds prompts and participants for calendar-event enrichment.
/// </summary>
public sealed class EventInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for a calendar event.
    /// </summary>
    /// <param name="context">
    /// The derived interaction being processed.
    /// </param>
    /// <param name="sourceRef">
    /// The parsed source reference.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The filter prompt text.
    /// </returns>
    public string BuildFilterPrompt(
        EnrichInteractionContext context, ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot)
    {
        var calendarEvent = InteractionPromptHelper.LoadCalendarEvent(sourceRef, snapshot);
        var builder = new StringBuilder();
        builder.AppendLine(
            $"Interaction type: {InteractionPromptHelper.FormatInteractionType(sourceRef.InteractionType)}");
        builder.AppendLine(
            $"Date range: {InteractionPromptHelper.FormatDateRange(
                context.Interaction.StartedAtUtc, context.Interaction.EndedAtUtc)}"
        );

        if (!string.IsNullOrWhiteSpace(context.Interaction.Title))
        {
            builder.AppendLine($"Title: {context.Interaction.Title}");
        }

        if (!string.IsNullOrWhiteSpace(context.Interaction.Description))
        {
            builder.AppendLine($"Description: {context.Interaction.Description}");
        }

        string[] participantNames = ExtractRawParticipants(sourceRef, snapshot)
            .Select(participant => participant.Name)
            .Concat(context.LinkedContactNames)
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

            string preview = ConvertHeuristics.BestNonEmpty(
                calendarEvent.BodyPreview, calendarEvent.BodyContent) ?? string.Empty;
            if (preview.Length > 0)
            {
                builder.AppendLine(
                    $"Notes preview: {preview[..Math.Min(
                        preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}"
                );
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Extracts participants from the calendar event.
    /// </summary>
    /// <param name="sourceRef">
    /// The parsed source reference.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The extracted participants.
    /// </returns>
    public IReadOnlyList<(
        string? Address, string? Name, string? LinkedInProfileUrl
    )> ExtractRawParticipants(ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot)
    {
        var participants = new List<(string? Address, string? Name, string? LinkedInProfileUrl)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var calendarEvent = InteractionPromptHelper.LoadCalendarEvent(sourceRef, snapshot);
        if (calendarEvent is not null)
        {
            InteractionPromptHelper.AddParticipant(
                participants, seen, calendarEvent.OrganizerAddress, calendarEvent.OrganizerName, null);
        }

        foreach (var attendee in InteractionPromptHelper.LoadCalendarAttendees(sourceRef, snapshot))
        {
            InteractionPromptHelper.AddParticipant(participants, seen, attendee.Address, attendee.DisplayName, null);
        }

        return participants;
    }

    /// <summary>
    /// Builds the enrichment prompt for a calendar event.
    /// </summary>
    /// <param name="context">
    /// The derived interaction being processed.
    /// </param>
    /// <param name="sourceRef">
    /// The parsed source reference.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The enrichment prompt text.
    /// </returns>
    public string BuildEnrichmentPrompt(
        EnrichInteractionContext context, ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot)
    {
        var calendarEvent = InteractionPromptHelper.LoadCalendarEvent(sourceRef, snapshot);
        var rawParticipants = ExtractRawParticipants(sourceRef, snapshot);
        string?[] promptNames = context.LinkedContactNames.Concat(
            rawParticipants.Select(participant => participant.Name)).ToArray();
        var displayNameMap = InteractionPromptHelper.BuildDisplayNameMap(promptNames);
        string[] displayParticipants = context.LinkedContactNames
            .Concat(rawParticipants.Select(participant => participant.Name))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => InteractionPromptHelper.PreferredDisplayName(name, displayNameMap))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var builder = new StringBuilder();
        builder.AppendLine(
            $"Interaction type: {InteractionPromptHelper.FormatInteractionType(sourceRef.InteractionType)}");
        if (displayParticipants.Length > 0)
        {
            builder.AppendLine($"Participants: {string.Join(", ", displayParticipants)}");
            if (displayParticipants.Length == 1)
            {
                builder.AppendLine($"Primary counterpart: {displayParticipants[0]}");
            }
        }

        builder.AppendLine(
            $"Date range: {InteractionPromptHelper.FormatDateRange(
                context.Interaction.StartedAtUtc, context.Interaction.EndedAtUtc)}"
        );
        if (!string.IsNullOrWhiteSpace(context.Interaction.Description))
        {
            builder.AppendLine($"Existing description: {context.Interaction.Description}");
        }

        builder.AppendLine(
            "Name preference: Use first names in the summary unless a surname is required to avoid confusion.");

        if (calendarEvent is not null)
        {
            string organizer = InteractionPromptHelper.PreferredDisplayName(
                calendarEvent.OrganizerName, displayNameMap);
            string? userRole = InteractionPromptHelper.InferCalendarUserRole(
                calendarEvent.OrganizerName, context.LinkedContactNames);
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

            string? location = ConvertHeuristics.BestNonEmpty(
                calendarEvent.LocationDisplayName, context.Interaction.LocationText);
            if (!string.IsNullOrWhiteSpace(location))
            {
                builder.AppendLine($"Location: {location}");
            }

            string[] attendees = InteractionPromptHelper.LoadCalendarAttendees(sourceRef, snapshot)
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
                builder.AppendLine(
                    $"Preview: {preview[..Math.Min(
                        preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}"
                );
            }
        }

        return builder.ToString().TrimEnd();
    }
}
