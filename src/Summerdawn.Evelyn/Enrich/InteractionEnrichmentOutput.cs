namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the structured output returned by the interaction enrichment agent.
/// </summary>
/// <param name="Summary">The enriched summary text.</param>
/// <param name="Topics">The reusable topic tags extracted from the interaction.</param>
/// <param name="SuggestedContacts">Additional contacts suggested by the agent.</param>
public sealed record InteractionEnrichmentOutput(
    string? Summary,
    IReadOnlyList<string> Topics,
    IReadOnlyList<SuggestedContact> SuggestedContacts);

/// <summary>
/// Represents a contact suggestion returned by the interaction enrichment agent.
/// </summary>
/// <param name="Name">The suggested contact name.</param>
/// <param name="Evidence">The short evidence string that explains the suggestion.</param>
public sealed record SuggestedContact(
    string Name,
    string? Evidence);
