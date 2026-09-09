namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents a federation grant that is safe to list without its API key.
/// </summary>
/// <param name="Id">The identifier of the grant.</param>
/// <param name="Name">The friendly name of the external caller.</param>
/// <param name="PolicyText">The current policy that governs access.</param>
/// <param name="CreatedUtc">The UTC time when the grant was created.</param>
/// <param name="LastUpdatedUtc">The UTC time when the grant was last updated.</param>
public sealed record FederationGrantSummary(string Id, string Name, string PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);
