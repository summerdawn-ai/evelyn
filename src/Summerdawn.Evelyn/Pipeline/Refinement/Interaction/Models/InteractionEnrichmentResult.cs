namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the structured output returned by the interaction enrichment agent.
/// </summary>
/// <param name="Summary">The enriched summary, when one could be inferred.</param>
/// <param name="Topics">The reusable topic tags extracted from the interaction.</param>
/// <param name="SuggestedMentions">Additional mention identities suggested by the agent.</param>
public sealed record InteractionEnrichmentResult(string? Summary, IReadOnlyList<string> Topics, IReadOnlyList<SuggestedInteractionMention> SuggestedMentions);
