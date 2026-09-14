namespace Summerdawn.Evelyn.Api.Configuration;

/// <summary>
/// Specifies the authentication mode for the API.
/// </summary>
public enum AuthenticationMode
{
    /// <summary>
    /// Allows anonymous access to the normal API surfaces.
    /// </summary>
    None,

    /// <summary>
    /// Requires the configured API key for the normal API surfaces.
    /// </summary>
    ApiKey,
}
