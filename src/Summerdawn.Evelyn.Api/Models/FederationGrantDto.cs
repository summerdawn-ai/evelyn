namespace Summerdawn.Evelyn.Api.Models;

/// <summary>
/// Represents a federation grant, including its API key.
/// </summary>
public sealed record FederationGrantDto(string Id, string Name, string PolicyText, string ApiKey, DateTime CreatedUtc, DateTime LastUpdatedUtc);
