namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Represents one LinkedIn download run persisted on disk.
/// </summary>
public sealed record LinkedInRun
{
    /// <summary>
    /// Gets or sets the current run status.
    /// </summary>
    public required string Status { get; set; }

    /// <summary>
    /// Gets the requested LinkedIn resource.
    /// </summary>
    public required string Resource { get; init; }

    /// <summary>
    /// Gets the LinkedIn API domain value used for the run.
    /// </summary>
    public required string Domain { get; init; }

    /// <summary>
    /// Gets the LinkedIn user identifier for the run.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// Gets the configured export output root.
    /// </summary>
    public required string OutputRoot { get; init; }

    /// <summary>
    /// Gets the resolved resource-specific output directory.
    /// </summary>
    public required string ResourceRoot { get; init; }

    /// <summary>
    /// Gets the concrete run folder.
    /// </summary>
    public required string RunFolder { get; init; }

    /// <summary>
    /// Gets or sets the LinkedIn snapshot API start value for the next page to fetch.
    /// A <see langword="null"/> value means the run is complete.
    /// </summary>
    public int? NextStart { get; set; }

    /// <summary>
    /// Gets or sets the last fully persisted page number.
    /// </summary>
    public int LastCompletedPageNumber { get; set; }

    /// <summary>
    /// Gets the UTC timestamp when the run started.
    /// </summary>
    public required DateTimeOffset StartedAtUtc { get; init; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the run finished.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>
    /// Gets the source run folder when this run continues a prior export.
    /// </summary>
    public string? SourceRunFolder { get; init; }
}
