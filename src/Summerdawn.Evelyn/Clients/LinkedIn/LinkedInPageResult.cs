namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents one LinkedIn DMA page fetch result.
/// </summary>
public sealed record LinkedInPageResult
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
    /// Gets the next LinkedIn start cursor, or <see langword="null"/> when the stream is complete.
    /// </summary>
    public required int? NextStart { get; init; }

    /// <summary>
    /// Gets whether this page completed the stream.
    /// </summary>
    public required bool IsDone { get; init; }
}
