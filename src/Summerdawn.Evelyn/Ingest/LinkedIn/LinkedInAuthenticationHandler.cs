using System.Net.Http.Headers;

namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Adds the LinkedIn bearer token and required headers to each outgoing request.
/// </summary>
public sealed class LinkedInAuthenticationHandler(string accessToken) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Linkedin-Version", "202312");
        request.Headers.TryAddWithoutValidation("X-Restli-Protocol-Version", "2.0.0");
        return base.SendAsync(request, cancellationToken);
    }
}
