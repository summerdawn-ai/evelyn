namespace Summerdawn.Evelyn.App.Models;

/// <summary>
/// Represents the user-specified API endpoint and optional API key for the app.
/// </summary>
/// <param name="BaseUrl">The absolute base URL of the Evelyn API host.</param>
/// <param name="ApiKey">The optional API key used for authenticated requests.</param>
public sealed record ConnectionSettings(string BaseUrl, string? ApiKey);
