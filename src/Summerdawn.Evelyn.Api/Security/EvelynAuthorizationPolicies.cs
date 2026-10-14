namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Defines authorization policies exposed by the Evelyn API.
/// </summary>
internal static class EvelynAuthorizationPolicies
{
    /// <summary>
    /// Identifies the policy for authenticating Evelyn users.
    /// </summary>
    public const string Default = "Default";

    /// <summary>
    /// Identifies the policy for authenticating federation callers.
    /// </summary>
    public const string Federation = "Federation";
}
