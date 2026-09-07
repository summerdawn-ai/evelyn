namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents the approved federation grant that a federation request is running for.
/// </summary>
/// <param name="FederationGrantId">The identifier of the federation grant.</param>
/// <param name="Name">The friendly name of the federation grant.</param>
/// <param name="PolicyText">The approved human-readable policy text.</param>
public sealed record FederationGrant(string FederationGrantId, string Name, string PolicyText);
