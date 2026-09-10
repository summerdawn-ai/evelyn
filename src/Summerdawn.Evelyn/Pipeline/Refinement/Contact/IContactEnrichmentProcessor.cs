namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Enriches one contact from its loaded source context.
/// </summary>
public interface IContactEnrichmentProcessor
{
    /// <summary>
    /// Builds and enriches one contact from its derived source context.
    /// </summary>
    public Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default);
}
