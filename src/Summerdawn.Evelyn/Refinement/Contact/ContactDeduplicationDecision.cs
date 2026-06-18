namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the structured contact-deduplication decision returned by the agent.
/// </summary>
/// <param name="Action">The chosen deduplication action.</param>
/// <param name="TargetContactId">The target contact identifier for attachments, or <see langword="null"/> otherwise.</param>
/// <param name="DisplayName">The suggested surviving display name.</param>
/// <param name="GivenName">The suggested surviving given name.</param>
/// <param name="FamilyName">The suggested surviving family name.</param>
/// <param name="Reason">The concise explanation for the decision.</param>
public sealed record ContactDeduplicationDecision(ContactDeduplicationAction Action, string? TargetContactId, string? DisplayName, string? GivenName, string? FamilyName,
    string? Reason);
