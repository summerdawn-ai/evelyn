namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Decides whether a candidate contact should attach, delete, or promote.
/// </summary>
public interface IContactDeduplicationProcessor
{
    /// <summary>
    /// Reviews one candidate contact and returns the structured deduplication decision.
    /// </summary>
    public Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default);
}
