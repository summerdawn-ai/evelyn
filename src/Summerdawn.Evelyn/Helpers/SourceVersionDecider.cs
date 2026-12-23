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
    /// Microsoft Graph normally supplies a change key. Without one, conversion cannot detect a change.
    /// LinkedIn connections are append-only because LinkedIn supplies neither a version nor a modification timestamp.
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
