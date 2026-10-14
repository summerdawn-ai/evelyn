using System.Security.Claims;
using System.Security.Principal;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Authenticates callers with the configured API key.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(IOptionsMonitor<ApiKeyAuthenticationOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // The default API policy is only registered when this key is configured, so reaching this branch indicates invalid setup.
        if (string.IsNullOrWhiteSpace(Options.ApiKey))
        {
            return Task.FromResult(AuthenticateResult.Fail("The API key is not configured."));
        }

        // Compare the request header directly with the configured key; the default API does not need claims for authorization.
        string apiKey = Request.Headers[Options.HeaderName].FirstOrDefault() ?? string.Empty;
        if (!string.Equals(apiKey, Options.ApiKey, StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.Fail("The API key is invalid."));
        }

        // ASP.NET requires an authenticated identity for RequireAuthenticatedUser, but no caller claims are needed here.
        var identity = new GenericIdentity(Scheme.Name, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
