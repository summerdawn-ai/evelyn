namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one persisted pipeline run in the raw database.
/// </summary>
/// <param name="Id">The run identifier.</param>
/// <param name="Type">The source table name.</param>
/// <param name="State">The run state.</param>
/// <param name="DetailsJson">The import checkpoint or cleanup summary.</param>
/// <param name="LastErrorResponseJson">The serialized last error response, when present.</param>
/// <param name="CreatedAtUtc">The UTC timestamp when the run started.</param>
/// <param name="UpdatedAtUtc">The UTC timestamp when the run was last updated.</param>
public sealed record RunRecord(Guid Id, string Type, string State, string DetailsJson, string? LastErrorResponseJson, DateTime CreatedAtUtc, DateTime UpdatedAtUtc)
{
    /// <summary>
    /// Gets the pipeline operation performed on the source table.
    /// </summary>
    public string Operation { get; init; } = "Import";
}
