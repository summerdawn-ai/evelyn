namespace Summerdawn.Evelyn;

/// <summary>
/// Represents the deterministic keep-or-filter decision made before conversion mutates the derived graph.
/// </summary>
/// <param name="IsIrrelevant">Indicates whether the interaction should be considered irrelevant and skipped.</param>
/// <param name="Reason">Gets the human-readable explanation for the matched filter rule when the interaction should be skipped.</param>
public sealed record InteractionFilterResult(bool IsIrrelevant, string? Reason)
{
    /// <summary>
    /// Gets the keep result used when no deterministic filter rule matched.
    /// </summary>
    public static InteractionFilterResult Keep { get; } = new(false, null);

    /// <summary>
    /// Creates a result that stores the interaction as irrelevant for a deterministic reason.
    /// </summary>
    public static InteractionFilterResult Filter(string reason) =>
        new(true, reason);
}
