namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents the body used to update a federation grant.
/// </summary>
public sealed record FederationGrantDtoForUpdate(string Name, string PolicyText);
