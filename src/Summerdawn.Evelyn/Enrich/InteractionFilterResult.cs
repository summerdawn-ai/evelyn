namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the outcome of privacy and importance filtering for an interaction.
/// </summary>
/// <param name="IsPrivate">
/// Indicates whether the interaction should be hidden for privacy reasons.
/// </param>
/// <param name="IsIrrelevant">
/// Indicates whether the interaction is irrelevant for relationship intelligence.
/// </param>
/// <param name="Reason">
/// Gets the short explanation returned by the filter agent.
/// </param>
public sealed record InteractionFilterResult(bool IsPrivate, bool IsIrrelevant, string? Reason);
