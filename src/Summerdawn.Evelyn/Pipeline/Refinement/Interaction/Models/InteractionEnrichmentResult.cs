namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the structured output returned by the interaction enrichment agent.
/// </summary>
/// <param name="Summary">The enriched summary text, or null when no usable enrichment was produced.</param>
/// <param name="Topics">The reusable topic tags extracted from the interaction.</param>
/// <param name="SuggestedMentions">Additional mention identities suggested by the agent.</param>
public sealed record InteractionEnrichmentResult(string? Summary, IReadOnlyList<string> Topics, IReadOnlyList<SuggestedInteractionMention> SuggestedMentions);
