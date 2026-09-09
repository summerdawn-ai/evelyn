namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents the administrator input used to create a federation peer.
/// </summary>
/// <param name="Name">The friendly name used to address the peer.</param>
/// <param name="EndpointUrl">The peer's federation A2A endpoint.</param>
/// <param name="ApiKey">The key this instance presents to the peer.</param>
/// <param name="SkipValidation">Indicates whether to save the peer without contacting its policy endpoint.</param>
public sealed record CreateFederationPeerRequest(string Name, string EndpointUrl, string ApiKey, bool SkipValidation = false);
