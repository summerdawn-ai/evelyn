namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents the body used to update a federation peer.
/// </summary>
public sealed record FederationPeerDtoForUpdate(string Name, string EndpointUrl, string ApiKey, bool SkipValidation = false);
