using System.Text;

using Summerdawn.Evelyn.Database.Derived;
namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds prompts and participants for LinkedIn-conversation enrichment.
/// </summary>
public sealed class LinkedInInteractionPromptBuilder
{
    /// <summary>
    /// Builds the compact filter prompt for a LinkedIn conversation.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw LinkedIn source material for the interaction.</param>
    /// <returns>The compact prompt text sent to the privacy and importance filters.</returns>
    public string BuildFilterPrompt(InteractionEntity interaction, LinkedInInteractionRawContent rawContent)
    {
        var messages = rawContent.Messages;
        string[] existingParticipantNames = InteractionPromptHelper.GetExistingParticipantNames(interaction);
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
            .Concat(existingParticipantNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (participantNames.Length > 0)
        {
            builder.AppendLine($"Participants: {string.Join(", ", participantNames)}");
            builder.AppendLine($"Participant count: {participantNames.Length}");
        }

        string? subject = ConversionHeuristics.SummarizeSubjects(messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? interaction.Title;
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
            builder.AppendLine($"Preview: {preview[..Math.Min(preview.Length, InteractionPromptHelper.MaxLinkedInCharactersPerMessage)]}");
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the enrichment prompt for a LinkedIn conversation.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw LinkedIn source material for the interaction.</param>
    /// <returns>The richer prompt text sent to the interaction enrichment agent.</returns>
    public string BuildEnrichmentPrompt(InteractionEntity interaction, LinkedInInteractionRawContent rawContent)
    {
        var messages = rawContent.Messages;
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

        string? direction = InteractionPromptHelper.InferDirection(messages, existingParticipantNames, static message => message.FromName);
        if (direction is not null)
        {
            builder.AppendLine($"Direction: {direction}");
        }

        string? subject = ConversionHeuristics.SummarizeSubjects(messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? interaction.Title;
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
