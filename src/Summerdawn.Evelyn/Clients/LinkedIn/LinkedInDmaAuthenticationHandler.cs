using System.Net;
using System.Net.Http.Headers;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Adds the selected LinkedIn token and required DMA headers to each outgoing request.
/// </summary>
internal sealed class LinkedInDmaAuthenticationHandler(LinkedInAuthenticationSession session) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Authorize(request, await session.GetAccessTokenAsync(cancellationToken));
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            throw new InvalidOperationException(session.IsInteractive
                ? "LinkedIn rejected the saved login. Run 'evelyn login connector LinkedIn' again."
                : "LinkedIn rejected the configured access token. Replace the token and try again.");
        }

        return response;
    }

    internal static void Authorize(HttpRequestMessage request, string accessToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Linkedin-Version", "202312");
        request.Headers.TryAddWithoutValidation("X-Restli-Protocol-Version", "2.0.0");
    }
}
