namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the structured contact-deduplication decision returned by the agent.
/// </summary>
/// <param name="Action">The chosen deduplication action.</param>
/// <param name="TargetContactId">The target contact identifier for attachments, or <see langword="null"/> otherwise.</param>
public sealed record ContactDeduplicationDecision(ContactDeduplicationAction Action, string? TargetContactId);
