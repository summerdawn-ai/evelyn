using Summerdawn.Evelyn.Assistant;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Accepts only the existing user API-key scheme, including when a hosted agent is reused across requests.
/// </summary>
internal sealed class HttpInteractionWriteAccess(IHttpContextAccessor accessor) : IInteractionWriteAccess
{
    public bool IsOwner => accessor.HttpContext?.User.Identity is { IsAuthenticated: true, AuthenticationType: EvelynAuthenticationSchemes.ApiKey };
}
