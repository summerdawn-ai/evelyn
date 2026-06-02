namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents the outcome of comparing source contact evidence against the current contact indexes.
/// </summary>
public sealed record ContactComparisonResult(
    string ContactId,
    double Confidence,
    string Evidence,
    SuggestedContactIdentity? SuggestedIdentity);
