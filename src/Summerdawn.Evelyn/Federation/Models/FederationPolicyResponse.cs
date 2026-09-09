namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents the authenticated caller policy returned by a federation peer.
/// </summary>
/// <param name="Name">The peer's name for the current caller grant.</param>
/// <param name="PolicyText">The policy currently granted to this caller.</param>
public sealed record FederationPolicyResponse(string Name, string PolicyText);
