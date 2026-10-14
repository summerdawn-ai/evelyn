namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Defines values shared by federation authentication components.
/// </summary>
internal static class FederationAuthenticationDefaults
{
    /// <summary>
    /// Identifies the claim that carries the authenticated federation grant identifier.
    /// </summary>
    public const string FederationGrantIdClaimType = "evelyn:federation_grant_id";
}
