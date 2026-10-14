namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Defines the authentication schemes exposed by the Evelyn API.
/// </summary>
internal static class EvelynAuthenticationSchemes
{
    /// <summary>
    /// Identifies API-key authentication for Evelyn users and administrators.
    /// </summary>
    public const string ApiKey = "ApiKey";

    /// <summary>
    /// Identifies database-backed API-key authentication for federation callers.
    /// </summary>
    public const string FederationApiKey = "FederationApiKey";
}
