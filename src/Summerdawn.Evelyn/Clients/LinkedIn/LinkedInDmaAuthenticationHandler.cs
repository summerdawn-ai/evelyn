using System.Net.Http.Headers;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Adds the LinkedIn DMA bearer token and required headers to each outgoing request.
/// </summary>
internal sealed class LinkedInDmaAuthenticationHandler(string accessToken) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Linkedin-Version", "202312");
        request.Headers.TryAddWithoutValidation("X-Restli-Protocol-Version", "2.0.0");
        return base.SendAsync(request, cancellationToken);
    }
}
