using System.Text;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds prompts and participants for email-conversation enrichment.
/// </summary>
public sealed class EmailInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for an email conversation.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw email source material for the interaction.</param>
    /// <returns>The compact prompt text sent to the privacy and importance filters.</returns>
    public string BuildFilterPrompt(InteractionEntity interaction, EmailInteractionRawContent rawContent)
    {
        var messages = rawContent.Messages;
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

        string? subject = ConversionHeuristics.SummarizeSubjects(messages.Select(message => message.Subject))
            ?? interaction.Title;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            builder.AppendLine($"Subject: {subject}");
        }

        string preview = string.Join(" ", InteractionPromptHelper.SelectEmailMessagesForPrompt(messages)
                .Select(message => ConversionHeuristics.BestNonEmpty(message.BodyPreview, message.BodyContent))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .Take(3));
        if (preview.Length > 0)
        {
            builder.AppendLine($"Preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxEmailCharactersPerMessage)]}");
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the enrichment prompt for an email conversation.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw email source material for the interaction.</param>
    /// <returns>The richer prompt text sent to the interaction enrichment agent.</returns>
    public string BuildEnrichmentPrompt(InteractionEntity interaction, EmailInteractionRawContent rawContent)
    {
        var messages = rawContent.Messages;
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

        string? direction = InteractionPromptHelper.InferDirection(InteractionPromptHelper.SelectEmailMessagesForPrompt(messages),
            linkedContactNames,
            static message => message.SenderName ?? message.FromName);
        if (direction is not null)
        {
            builder.AppendLine($"Direction: {direction}");
        }

        string? subject = ConversionHeuristics.SummarizeSubjects(messages.Select(message => message.Subject))
            ?? interaction.Title;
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
                string sender = InteractionPromptHelper.PreferredDisplayName(message.SenderName ?? message.FromName, displayNameMap);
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
