namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents an administrator view of a federation grant, including its API key.
/// </summary>
/// <param name="Id">The identifier of the grant.</param>
/// <param name="Name">The friendly name of the external caller.</param>
/// <param name="PolicyText">The current policy that governs access.</param>
/// <param name="ApiKey">The API key issued to the external caller.</param>
/// <param name="CreatedUtc">The UTC time when the grant was created.</param>
/// <param name="LastUpdatedUtc">The UTC time when the grant was last updated.</param>
public sealed record FederationGrantDetails(string Id, string Name, string PolicyText, string ApiKey, DateTime CreatedUtc, DateTime LastUpdatedUtc);
