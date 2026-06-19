namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Decides whether a candidate contact should attach, delete, or promote.
/// </summary>
public interface IContactDeduplicator
{
    /// <summary>
    /// Reviews one candidate contact and returns the structured deduplication decision.
    /// </summary>
    public Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default);
}
