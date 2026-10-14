using Microsoft.AspNetCore.Authentication;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Configures API-key authentication.
/// </summary>
internal sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>
    /// Gets or sets the HTTP header that carries the API key.
    /// </summary>
    public string HeaderName { get; set; } = "X-Api-Key";

    /// <summary>
    /// Gets or sets the configured API key for the user authentication scheme.
    /// </summary>
    public string? ApiKey { get; set; }
}
