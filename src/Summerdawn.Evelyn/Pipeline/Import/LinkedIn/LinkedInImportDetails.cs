namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Represents the provider-specific checkpoint persisted for a direct LinkedIn import run.
/// </summary>
public sealed record LinkedInImportDetails
{
    /// <summary>
    /// Gets the LinkedIn user identifier for the run.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// Gets the optional OData-style filter.
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Gets the configured age policy independently of the resolved filter cutoff.
    /// </summary>
    public string? InteractionMaxAge { get; init; }

    /// <summary>
    /// Gets the UTC baseline used to filter records in an incremental run.
    /// </summary>
    public DateTime? IncrementalBaselineUtc { get; init; }

    /// <summary>
    /// Gets the greatest source timestamp imported by this run or carried forward from its preceding run.
    /// </summary>
    public DateTime? MaxSourceTimestampUtc { get; init; }

    /// <summary>
    /// Gets or sets the last fully persisted page number.
    /// </summary>
    public int LastCompletedPageNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of items written across all committed pages of this run.
    /// </summary>
    public int ImportedItemCount { get; set; }
}
