namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents a federation peer, including its API key.
/// </summary>
public sealed record FederationPeerDto(
    string Id,
    string Name,
    string EndpointUrl,
    string ApiKey,
    string? PolicyText,
    DateTime CreatedUtc,
    DateTime LastUpdatedUtc);
