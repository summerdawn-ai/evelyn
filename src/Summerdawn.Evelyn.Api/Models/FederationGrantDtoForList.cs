namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents a federation grant without its API key.
/// </summary>
public sealed record FederationGrantDtoForList(string Id, string Name, string PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);
