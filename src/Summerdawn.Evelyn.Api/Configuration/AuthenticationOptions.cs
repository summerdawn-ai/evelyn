namespace Summerdawn.Evelyn.Api.Configuration;

/// <summary>
/// Represents authentication settings for the API host.
/// </summary>
public sealed class AuthenticationOptions
{
    /// <summary>
    /// Gets or sets the authentication mode for the normal API surfaces.
    /// </summary>
    public AuthenticationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the API key used when <see cref="Mode"/> is <see cref="AuthenticationMode.ApiKey"/>.
    /// </summary>
    public string? ApiKey { get; set; }
}
