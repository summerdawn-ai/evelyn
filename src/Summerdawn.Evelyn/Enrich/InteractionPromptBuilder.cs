using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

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
        Func<EnrichInteractionContext, ParsedSourceReference, RawEnrichmentSnapshot, string>> filterPromptBuilders =
            new Dictionary<
                string,
                Func<EnrichInteractionContext, ParsedSourceReference, RawEnrichmentSnapshot, string>>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["EmailConversation"] = (
                    context, sourceRef, snapshot) => emailBuilder.BuildFilterPrompt(context, sourceRef, snapshot),
                ["LinkedInConversation"] = (
                    context, sourceRef, snapshot) => linkedInBuilder.BuildFilterPrompt(context, sourceRef, snapshot),
                ["CalendarEvent"] = (
                    context, sourceRef, snapshot) => eventBuilder.BuildFilterPrompt(context, sourceRef, snapshot),
            };

    private readonly IReadOnlyDictionary<string, Func<ParsedSourceReference, RawEnrichmentSnapshot, IReadOnlyList<(
        string? Address, string? Name, string? LinkedInProfileUrl)>>> participantExtractors =
        new Dictionary<string, Func<ParsedSourceReference, RawEnrichmentSnapshot, IReadOnlyList<(
            string? Address, string? Name, string? LinkedInProfileUrl)>>>(StringComparer.OrdinalIgnoreCase)
        {
            ["EmailConversation"] = (sourceRef, snapshot) => emailBuilder.ExtractRawParticipants(sourceRef, snapshot),
            ["LinkedInConversation"] = (
                sourceRef, snapshot) => linkedInBuilder.ExtractRawParticipants(sourceRef, snapshot),
            ["CalendarEvent"] = (sourceRef, snapshot) => eventBuilder.ExtractRawParticipants(sourceRef, snapshot),
        };

    private readonly IReadOnlyDictionary<
        string,
        Func<EnrichInteractionContext, ParsedSourceReference, RawEnrichmentSnapshot, string>>
        enrichmentPromptBuilders =
            new Dictionary<
                string,
                Func<EnrichInteractionContext, ParsedSourceReference, RawEnrichmentSnapshot, string>>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["EmailConversation"] = (
                    context, sourceRef, snapshot) => emailBuilder.BuildEnrichmentPrompt(context, sourceRef, snapshot),
                ["LinkedInConversation"] = (
                    context,
                    sourceRef,
                    snapshot) => linkedInBuilder.BuildEnrichmentPrompt(context, sourceRef, snapshot),
                ["CalendarEvent"] = (
                    context, sourceRef, snapshot) => eventBuilder.BuildEnrichmentPrompt(context, sourceRef, snapshot),
            };

    /// <summary>
    /// Builds the compact prompt used by the privacy and importance filters.
    /// </summary>
    /// <param name="context">
    /// The derived interaction being processed.
    /// </param>
    /// <param name="sourceRef">
    /// The parsed source reference for the interaction.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The filter prompt text.
    /// </returns>
    public string BuildFilterPrompt(
        EnrichInteractionContext context, ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot) =>
        Resolve(filterPromptBuilders, sourceRef.InteractionType)(context, sourceRef, snapshot);

    /// <summary>
    /// Extracts the raw participants visible in the source material for deterministic contact creation.
    /// </summary>
    /// <param name="sourceRef">
    /// The parsed source reference for the interaction.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The extracted participants as address, display name, and LinkedIn profile triples.
    /// </returns>
    public IReadOnlyList<(
        string? Address, string? Name, string? LinkedInProfileUrl
    )> ExtractRawParticipants(ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot) =>
        Resolve(participantExtractors, sourceRef.InteractionType)(sourceRef, snapshot);

    /// <summary>
    /// Builds the richer prompt sent to the interaction enrichment agent.
    /// </summary>
    /// <param name="context">
    /// The derived interaction being processed.
    /// </param>
    /// <param name="sourceRef">
    /// The parsed source reference for the interaction.
    /// </param>
    /// <param name="snapshot">
    /// The raw snapshot used to reload source material.
    /// </param>
    /// <returns>
    /// The enrichment prompt text.
    /// </returns>
    public string BuildEnrichmentPrompt(
        EnrichInteractionContext context, ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot) =>
        Resolve(enrichmentPromptBuilders, sourceRef.InteractionType)(context, sourceRef, snapshot);

    /// <summary>
    /// Looks up the type-specific builder delegate for a derived interaction type.
    /// </summary>
    private static TValue Resolve<TValue>(IReadOnlyDictionary<string, TValue> dictionary, string interactionType) =>
        dictionary.TryGetValue(interactionType, out var value)
            ? value
            : throw new InvalidOperationException(
                $"No interaction input builder is registered for type '{interactionType}'.");
}
