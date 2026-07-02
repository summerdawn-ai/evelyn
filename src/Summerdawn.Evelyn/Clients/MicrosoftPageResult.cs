namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents one Microsoft Graph page fetch result.
/// </summary>
public sealed record MicrosoftPageResult
{
    /// <summary>
    /// Gets the raw JSON payload for the fetched page.
    /// </summary>
    public required string Json { get; init; }

    /// <summary>
    /// Gets the number of source items contained in the page.
    /// </summary>
    public required int ItemCount { get; init; }

    /// <summary>
    /// Gets the continuation token to request next, or <see langword="null"/> when the stream is complete.
    /// </summary>
    public required string? ContinuationToken { get; init; }

    /// <summary>
    /// Gets whether this page completed the full Microsoft page stream.
    /// </summary>
    public required bool IsDone { get; init; }
}
