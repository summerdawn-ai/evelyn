using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Routes interaction prompt-building work to the source-specific enrich builders.
/// </summary>
public sealed class InteractionPromptBuilder(
    EmailInteractionPromptBuilder emailBuilder, LinkedInInteractionPromptBuilder linkedInBuilder,
    EventInteractionPromptBuilder eventBuilder)
{
    private readonly IReadOnlyDictionary<
        string,
        Func<InteractionEntity, InteractionRawContent, string>> filterPromptBuilders =
            new Dictionary<
                string,
                Func<InteractionEntity, InteractionRawContent, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["EmailConversation"] = (interaction, rawContent) => emailBuilder.BuildFilterPrompt(interaction, (EmailInteractionRawContent)rawContent),
                ["LinkedInConversation"] = (interaction, rawContent) => linkedInBuilder.BuildFilterPrompt(interaction, (LinkedInInteractionRawContent)rawContent),
                ["CalendarEvent"] = (interaction, rawContent) => eventBuilder.BuildFilterPrompt(interaction, (CalendarInteractionRawContent)rawContent),
            };

    private readonly IReadOnlyDictionary<
        string,
        Func<InteractionEntity, InteractionRawContent, string>>
        enrichmentPromptBuilders =
            new Dictionary<
                string,
                Func<InteractionEntity, InteractionRawContent, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["EmailConversation"] = (interaction, rawContent) => emailBuilder.BuildEnrichmentPrompt(interaction, (EmailInteractionRawContent)rawContent),
                ["LinkedInConversation"] = (interaction, rawContent) => linkedInBuilder.BuildEnrichmentPrompt(interaction, (LinkedInInteractionRawContent)rawContent),
                ["CalendarEvent"] = (interaction, rawContent) => eventBuilder.BuildEnrichmentPrompt(interaction, (CalendarInteractionRawContent)rawContent),
            };

    /// <summary>
    /// Builds the compact prompt used by the privacy and importance filters.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw source material loaded for the interaction.</param>
    /// <returns>The compact prompt text sent to the privacy and importance filters.</returns>
    public string BuildFilterPrompt(InteractionEntity interaction, InteractionRawContent rawContent) =>
        Resolve(filterPromptBuilders, interaction.Type)(interaction, rawContent);

    /// <summary>
    /// Builds the richer prompt sent to the interaction enrichment agent.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw source material loaded for the interaction.</param>
    /// <returns>The richer prompt text sent to the interaction enrichment agent.</returns>
    public string BuildEnrichmentPrompt(InteractionEntity interaction, InteractionRawContent rawContent) =>
        Resolve(enrichmentPromptBuilders, interaction.Type)(interaction, rawContent);

    /// <summary>
    /// Looks up the type-specific builder delegate for a derived interaction type.
    /// </summary>
    private static TValue Resolve<TValue>(IReadOnlyDictionary<string, TValue> dictionary, string interactionType) =>
        dictionary.TryGetValue(interactionType, out var value)
            ? value
            : throw new InvalidOperationException(
                $"No interaction input builder is registered for type '{interactionType}'.");
}
