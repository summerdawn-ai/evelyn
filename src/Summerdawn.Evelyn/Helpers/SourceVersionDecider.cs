namespace Summerdawn.Evelyn;

/// <summary>
/// Decides when deterministic source-backed rows should be replaced or backfilled.
/// </summary>
internal static class SourceVersionDecider
{
    /// <summary>
    /// Determines whether the existing row should be replaced from the incoming deterministic source snapshot.
    /// </summary>
    /// <remarks>
    /// A missing incoming version is treated as "no authoritative version token was supplied", not as "unchanged".
    /// Callers that need to clear a previously stored version must make that broader refresh decision explicitly.
    /// </remarks>
    public static bool ShouldReplace(string? existingVersion, string? incomingVersion)
    {
        if (string.IsNullOrWhiteSpace(incomingVersion))
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(existingVersion)
            || !string.Equals(existingVersion, incomingVersion, StringComparison.Ordinal);
    }

    /// <summary>
    /// Determines whether the existing row should be updated only to backfill source-tracking metadata.
    /// </summary>
    public static bool ShouldBackfillTracking(string? existingReference, string? existingVersion, string? incomingReference, string? incomingVersion) =>
        (string.IsNullOrWhiteSpace(existingReference) && !string.IsNullOrWhiteSpace(incomingReference))
        || (string.IsNullOrWhiteSpace(existingVersion) && !string.IsNullOrWhiteSpace(incomingVersion));
}
