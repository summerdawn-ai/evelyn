namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents an administrator view of a federation peer.
/// </summary>
/// <param name="Id">The identifier of the peer.</param>
/// <param name="Name">The friendly name used to address the peer.</param>
/// <param name="EndpointUrl">The peer's federation A2A endpoint.</param>
/// <param name="ApiKey">The key this instance presents to the peer.</param>
/// <param name="PolicyText">The policy retrieved from the peer.</param>
/// <param name="CreatedUtc">The UTC time when the peer was created.</param>
/// <param name="LastUpdatedUtc">The UTC time when the peer was last updated.</param>
public sealed record FederationPeerDetails(
    string Id,
    string Name,
    string EndpointUrl,
    string ApiKey,
    string? PolicyText,
    DateTime CreatedUtc,
    DateTime LastUpdatedUtc);
