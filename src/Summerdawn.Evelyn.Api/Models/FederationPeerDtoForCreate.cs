namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents the body used to create a federation peer.
/// </summary>
public sealed record FederationPeerDtoForCreate(string Name, string EndpointUrl, string ApiKey, bool SkipValidation = false);
