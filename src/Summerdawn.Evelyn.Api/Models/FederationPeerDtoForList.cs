namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents a federation peer without its API key.
/// </summary>
public sealed record FederationPeerDtoForList(string Id, string Name, string EndpointUrl, string? PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);
