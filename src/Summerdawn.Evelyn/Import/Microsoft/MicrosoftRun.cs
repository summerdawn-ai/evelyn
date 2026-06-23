namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Represents one Microsoft Graph download run persisted on disk.
/// </summary>
public sealed record MicrosoftRun
{
    /// <summary>
    /// Gets or sets the current run status.
    /// </summary>
    public required string Status { get; set; }

    /// <summary>
    /// Gets the requested Microsoft resource.
    /// </summary>
    public required string Resource { get; init; }

    /// <summary>
    /// Gets the Microsoft Graph endpoint segment for the resource.
    /// </summary>
    public required string EndpointSegment { get; init; }

    /// <summary>
    /// Gets the Microsoft user identifier for the run.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// Gets the Microsoft tenant identifier for the run.
    /// </summary>
    public required string TenantId { get; init; }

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
    /// Gets the optional OData filter for the run.
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Gets the optional calendar start timestamp.
    /// </summary>
    public string? StartDateTime { get; init; }

    /// <summary>
    /// Gets the optional calendar end timestamp.
    /// </summary>
    public string? EndDateTime { get; init; }

    /// <summary>
    /// Gets the current calendar slice start timestamp.
    /// </summary>
    public string? CalendarSliceStartDateTime { get; set; }

    /// <summary>
    /// Gets the current calendar slice end timestamp.
    /// </summary>
    public string? CalendarSliceEndDateTime { get; set; }

    /// <summary>
    /// Gets the effective select clause.
    /// </summary>
    public required string Select { get; init; }

    /// <summary>
    /// Gets or sets the next page URL to request.
    /// </summary>
    public string? NextLink { get; set; }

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
    /// Gets the requested page size.
    /// </summary>
    public int PageSize { get; init; }
}
