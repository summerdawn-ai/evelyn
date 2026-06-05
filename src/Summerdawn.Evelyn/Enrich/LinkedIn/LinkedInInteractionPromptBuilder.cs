using System.Text;

using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Builds prompts and participants for LinkedIn-conversation enrichment.
/// </summary>
public sealed class LinkedInInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for a LinkedIn conversation.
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
        var messages = InteractionPromptHelper.LoadLinkedInMessages(sourceRef, snapshot);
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

        string? subject = ConvertHeuristics.SummarizeSubjects(
            messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? context.Interaction.Title;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            builder.AppendLine($"Subject: {subject}");
        }

        string preview = string.Join(" ", InteractionPromptHelper.SelectLinkedInMessagesForPrompt(messages)
                .Select(message => message.Content)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .Take(3));
        if (preview.Length > 0)
        {
            builder.AppendLine(
                $"Preview: {preview[..Math.Min(
                    preview.Length, InteractionPromptHelper.MaxLinkedInCharactersPerMessage)]}"
            );
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Extracts participants from the LinkedIn conversation window.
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

        foreach (var message in InteractionPromptHelper.LoadLinkedInMessages(sourceRef, snapshot))
        {
            InteractionPromptHelper.AddParticipant(
                participants, seen, null, message.FromName, message.SenderProfileUrl);

            string[] urls = ConvertHeuristics.ParseStringArray(message.RecipientProfileUrlsJson);
            if (urls.Length == 0)
            {
                InteractionPromptHelper.AddParticipant(participants, seen, null, message.ToName, null);
            }
            else
            {
                foreach (string url in urls)
                {
                    InteractionPromptHelper.AddParticipant(participants, seen, null, message.ToName, url);
                }
            }
        }

        return participants;
    }

    /// <summary>
    /// Builds the enrichment prompt for a LinkedIn conversation.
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
        var messages = InteractionPromptHelper.LoadLinkedInMessages(sourceRef, snapshot);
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

        string? direction = InteractionPromptHelper.InferDirection(
            messages, context.LinkedContactNames, static message => message.FromName);
        if (direction is not null)
        {
            builder.AppendLine($"Direction: {direction}");
        }

        string? subject = ConvertHeuristics.SummarizeSubjects(
            messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? context.Interaction.Title;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            builder.AppendLine($"Subject: {subject}");
        }

        var promptMessages = InteractionPromptHelper.SelectLinkedInMessagesForPrompt(messages);
        if (promptMessages.Count > 0)
        {
            builder.AppendLine($"Message count: {messages.Count}");
            builder.AppendLine("Messages:");
            foreach (var message in promptMessages)
            {
                string sender = InteractionPromptHelper.PreferredDisplayName(message.FromName, displayNameMap);
                string content = (message.Content ?? string.Empty).Trim();
                if (content.Length == 0)
                {
                    continue;
                }

                if (content.Length > InteractionPromptHelper.MaxLinkedInCharactersPerMessage)
                {
                    content = content[..InteractionPromptHelper.MaxLinkedInCharactersPerMessage];
                }

                builder.AppendLine($"  - {sender}: {content}");
            }
        }

        return builder.ToString().TrimEnd();
    }
}
