namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents authentication settings for an HTTP endpoint.
/// </summary>
public sealed class AuthenticationOptions
{
    /// <summary>
    /// Gets or sets the authentication mode.
    /// </summary>
    public AuthenticationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the API key used when <see cref="Mode"/> is <see cref="AuthenticationMode.ApiKey"/>.
    /// </summary>
    public string? ApiKey { get; set; }
}
