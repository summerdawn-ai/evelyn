namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the structured contact-deduplication decision returned by the agent.
/// </summary>
/// <param name="Action">The chosen deduplication action.</param>
/// <param name="TargetContactId">The target contact identifier for attachments, or <see langword="null"/> otherwise.</param>
/// <param name="Reason">The short factual rationale returned by the agent, or <see langword="null"/> when omitted.</param>
public sealed record ContactDeduplicationDecision(ContactDeduplicationAction Action, string? TargetContactId, string? Reason);
