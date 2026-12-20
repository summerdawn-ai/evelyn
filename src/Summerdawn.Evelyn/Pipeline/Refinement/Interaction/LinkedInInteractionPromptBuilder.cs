using System.Text;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Builds prompts and participants for LinkedIn-conversation enrichment.
/// </summary>
internal sealed class LinkedInInteractionPromptBuilder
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

        builder.AppendSection("Conversation Preview");
        string? subject = InteractionHelper.SummarizeSubjects(messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? interaction.Title;
        builder.AppendIfPresent("Subject", subject);

        string preview = string.Join(" ", InteractionPromptHelper.SelectMessagesForPrompt(messages, InteractionPromptHelper.MaxLinkedInMessages)
                .Select(message => message.Content)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .Take(3));
        if (preview.Length == 0)
        {
            builder.AppendLine(messages.Count == 0 ? "Messages: None." : "Preview: Unavailable.");
        }
        else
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

        string? direction = InteractionPromptHelper.InferDirection(messages, existingParticipantNames, static message => message.FromName);
        if (direction is not null)
        {
            builder.AppendLine($"Direction: {direction}");
        }

        string? subject = InteractionHelper.SummarizeSubjects(messages.Select(message => message.ConversationTitle ?? message.Subject))
            ?? interaction.Title;
        builder.AppendIfPresent("Subject", subject);

        var promptMessages = InteractionPromptHelper.SelectMessagesForPrompt(messages, InteractionPromptHelper.MaxLinkedInMessages);
        InteractionPromptHelper.AppendMessageExcerpts(builder, messages.Count, promptMessages.Select(message =>
            ((DateTime?)message.SentAtUtc, InteractionPromptHelper.PreferredDisplayName(message.FromName, displayNameMap), message.Content)).ToArray(),
            InteractionPromptHelper.MaxLinkedInCharactersPerMessage);

        InteractionPromptHelper.AppendPreviousEnrichment(builder, interaction);
        return builder.ToString().TrimEnd();
    }
}
