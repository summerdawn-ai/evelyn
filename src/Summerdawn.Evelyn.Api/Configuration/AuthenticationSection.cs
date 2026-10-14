using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.Configuration;

/// <summary>
/// Represents the API authentication configuration section.
/// </summary>
public sealed class AuthenticationSection
{
    /// <summary>
    /// Gets or sets the authentication mode.
    /// </summary>
    public AuthenticationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the API key required when the authentication mode is <see cref="AuthenticationMode.ApiKey"/>.
    /// </summary>
    public string? ApiKey { get; set; }
}
