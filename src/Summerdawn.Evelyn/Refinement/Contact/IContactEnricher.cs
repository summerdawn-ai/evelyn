namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Enriches one contact from its loaded source context.
/// </summary>
public interface IContactEnricher
{
    /// <summary>
    /// Builds and enriches one contact from its derived source context.
    /// </summary>
    public Task<ContactEnricherResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default);
}
