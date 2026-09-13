namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents the body used to create a federation grant.
/// </summary>
public sealed record FederationGrantDtoForCreate(string Name, string PolicyText);
