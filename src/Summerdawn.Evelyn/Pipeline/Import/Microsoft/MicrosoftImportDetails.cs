namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Represents the provider-specific resume details persisted for a direct Microsoft import run.
/// </summary>
public sealed record MicrosoftImportDetails
{
    /// <summary>
    /// Gets the Microsoft Graph user identifier for the run.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// Gets the optional OData filter.
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Gets the UTC baseline for incremental import processing.
    /// </summary>
    public DateTime? IncrementalBaselineUtc { get; init; }

    /// <summary>
    /// Gets the greatest source timestamp imported by this run or carried forward from its preceding run.
    /// </summary>
    public DateTime? MaxSourceTimestampUtc { get; init; }

    /// <summary>
    /// Gets the effective select clause for the import.
    /// </summary>
    public required string Select { get; init; }

    /// <summary>
    /// Gets or sets the continuation token for the next page request.
    /// </summary>
    public string? ContinuationToken { get; set; }

    /// <summary>
    /// Gets or sets whether the provider marked the last committed page as final.
    /// </summary>
    public bool IsDone { get; set; }

    /// <summary>
    /// Gets or sets the last fully persisted page number.
    /// </summary>
    public int LastCompletedPageNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of items written across all committed pages of this run.
    /// </summary>
    public int ImportedItemCount { get; set; }

    /// <summary>
    /// Gets the requested page size.
    /// </summary>
    public int PageSize { get; init; }
}
