namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents authentication options for an HTTP client.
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
