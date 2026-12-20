using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Builds filter and enrichment prompts using the builder for each interaction type.
/// </summary>
internal sealed class InteractionPromptBuilder(EmailInteractionPromptBuilder emailBuilder, LinkedInInteractionPromptBuilder linkedInBuilder, EventInteractionPromptBuilder eventBuilder)
{
    private readonly IReadOnlyDictionary<InteractionType, Func<InteractionEntity, InteractionRawContent, string>> filterPromptBuilders =
            new Dictionary<InteractionType, Func<InteractionEntity, InteractionRawContent, string>>
            {
                [InteractionType.EmailConversation] = (interaction, rawContent) => emailBuilder.BuildFilterPrompt(interaction, (EmailInteractionRawContent)rawContent),
                [InteractionType.LinkedInConversation] = (interaction, rawContent) => linkedInBuilder.BuildFilterPrompt(interaction, (LinkedInInteractionRawContent)rawContent),
                [InteractionType.CalendarEvent] = (interaction, rawContent) => eventBuilder.BuildFilterPrompt(interaction, (CalendarInteractionRawContent)rawContent),
            };

    private readonly IReadOnlyDictionary<InteractionType, Func<InteractionEntity, InteractionRawContent, string>>
        enrichmentPromptBuilders =
            new Dictionary<InteractionType, Func<InteractionEntity, InteractionRawContent, string>>
            {
                [InteractionType.EmailConversation] = (interaction, rawContent) => emailBuilder.BuildEnrichmentPrompt(interaction, (EmailInteractionRawContent)rawContent),
                [InteractionType.LinkedInConversation] = (interaction, rawContent) => linkedInBuilder.BuildEnrichmentPrompt(interaction, (LinkedInInteractionRawContent)rawContent),
                [InteractionType.CalendarEvent] = (interaction, rawContent) => eventBuilder.BuildEnrichmentPrompt(interaction, (CalendarInteractionRawContent)rawContent),
            };

    /// <summary>
    /// Builds a compact preview of the interaction and its participants for the privacy and importance filters.
    /// </summary>
    public string BuildFilterPrompt(InteractionEntity interaction, InteractionRawContent rawContent) =>
        Resolve(filterPromptBuilders, interaction.Type)(interaction, rawContent);

    /// <summary>
    /// Builds the enrichment prompt from interaction details, source excerpts and any saved summary and generated topics.
    /// </summary>
    public string BuildEnrichmentPrompt(InteractionEntity interaction, InteractionRawContent rawContent) =>
        Resolve(enrichmentPromptBuilders, interaction.Type)(interaction, rawContent);

    /// <summary>
    /// Looks up the type-specific builder delegate for a derived interaction type.
    /// </summary>
    private static TValue Resolve<TValue>(IReadOnlyDictionary<InteractionType, TValue> dictionary, InteractionType interactionType) =>
        dictionary.TryGetValue(interactionType, out var value)
            ? value
            : throw new InvalidOperationException($"No interaction input builder is registered for type '{interactionType}'.");
}

