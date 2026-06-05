namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the structured result returned by the contact-enrichment agent.
/// </summary>
/// <param name="Summary">
/// The contact summary, when one could be inferred.
/// </param>
/// <param name="Topics">
/// The reusable topic tags extracted for the contact.
/// </param>
public sealed record ContactEnricherResult(string? Summary, IReadOnlyList<string> Topics);
