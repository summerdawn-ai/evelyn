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
    /// Gets the optional OData filter applied to the import.
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Gets the optional overall calendar range start.
    /// </summary>
    public string? StartDateTime { get; init; }

    /// <summary>
    /// Gets the optional overall calendar range end.
    /// </summary>
    public string? EndDateTime { get; init; }

    /// <summary>
    /// Gets the effective select clause for the import.
    /// </summary>
    public required string Select { get; init; }

    /// <summary>
    /// Gets or sets the continuation token for the next page request.
    /// </summary>
    public string? ContinuationToken { get; set; }

    /// <summary>
    /// Gets or sets the last fully persisted page number.
    /// </summary>
    public int LastCompletedPageNumber { get; set; }

    /// <summary>
    /// Gets the requested page size.
    /// </summary>
    public int PageSize { get; init; }
}
