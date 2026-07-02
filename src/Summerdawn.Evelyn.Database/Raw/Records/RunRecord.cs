namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one persisted direct-import run in the raw database.
/// </summary>
/// <param name="Id">The run identifier.</param>
/// <param name="Type">The provider/resource discriminator.</param>
/// <param name="State">The run state.</param>
/// <param name="DetailsJson">The provider-specific resume details payload.</param>
/// <param name="LastErrorResponseJson">The serialized last error response, when present.</param>
/// <param name="CreatedAtUtc">The UTC timestamp when the run row was created.</param>
/// <param name="UpdatedAtUtc">The UTC timestamp when the run row was last updated.</param>
public sealed record RunRecord(Guid Id, string Type, string State, string DetailsJson, string? LastErrorResponseJson, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);
