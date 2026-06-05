using System.Text;

using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Builds prompts and participants for email-conversation enrichment.
/// </summary>
public sealed class EmailInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for an email conversation.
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
        var messages = InteractionPromptHelper.LoadEmailMessages(sourceRef, snapshot);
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

        string? subject = ConvertHeuristics.SummarizeSubjects(messages.Select(message => message.Subject))
            ?? context.Interaction.Title;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            builder.AppendLine($"Subject: {subject}");
        }

        string preview = string.Join(" ", InteractionPromptHelper.SelectEmailMessagesForPrompt(messages)
                .Select(message => ConvertHeuristics.BestNonEmpty(message.BodyPreview, message.BodyContent))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .Take(3));
        if (preview.Length > 0)
        {
            builder.AppendLine(
                $"Preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}"
            );
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Extracts participants from the email conversation window.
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
        var messages = InteractionPromptHelper.LoadEmailMessages(sourceRef, snapshot);
        var messageIds = messages.Select(message => message.MessageId).ToHashSet(StringComparer.Ordinal);

        foreach (var message in messages)
        {
            InteractionPromptHelper.AddParticipant(
                participants,
                seen,
                message.SenderAddress ?? message.FromAddress,
                message.SenderName ?? message.FromName,
                null);
        }

        foreach (
            var participant in snapshot.EmailParticipants.Where(
                participant => messageIds.Contains(participant.MessageId))
        )
        {
            InteractionPromptHelper.AddParticipant(
                participants, seen, participant.Address, participant.DisplayName, null);
        }

        return participants;
    }

    /// <summary>
    /// Builds the enrichment prompt for an email conversation.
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
        var messages = InteractionPromptHelper.LoadEmailMessages(sourceRef, snapshot);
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
            InteractionPromptHelper.SelectEmailMessagesForPrompt(messages),
            context.LinkedContactNames,
            static message => message.SenderName ?? message.FromName);
        if (direction is not null)
        {
            builder.AppendLine($"Direction: {direction}");
        }

        string? subject = ConvertHeuristics.SummarizeSubjects(messages.Select(message => message.Subject))
            ?? context.Interaction.Title;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            builder.AppendLine($"Subject: {subject}");
        }

        var promptMessages = InteractionPromptHelper.SelectEmailMessagesForPrompt(messages);
        if (promptMessages.Count > 0)
        {
            builder.AppendLine($"Message count: {messages.Count}");
            builder.AppendLine("Messages:");
            foreach (var message in promptMessages)
            {
                string sender = InteractionPromptHelper.PreferredDisplayName(
                    message.SenderName ?? message.FromName, displayNameMap);
                string preview = (message.BodyPreview ?? message.BodyContent ?? string.Empty).Trim();
                if (preview.Length == 0)
                {
                    continue;
                }

                if (preview.Length > InteractionPromptHelper.MaxEmailCharactersPerMessage)
                {
                    preview = preview[..InteractionPromptHelper.MaxEmailCharactersPerMessage];
                }

                builder.AppendLine($"  - {sender}: {preview}");
            }
        }

        return builder.ToString().TrimEnd();
    }
}
