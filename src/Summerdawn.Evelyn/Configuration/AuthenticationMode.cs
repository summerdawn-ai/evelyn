namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Specifies the authentication mode for an HTTP endpoint.
/// </summary>
public enum AuthenticationMode
{
    /// <summary>
    /// Allows anonymous access.
    /// </summary>
    None,

    /// <summary>
    /// Requires the configured API key.
    /// </summary>
    ApiKey,
}
