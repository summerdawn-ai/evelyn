using System.Net.Http.Headers;

using Azure.Core;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Adds Microsoft Graph bearer tokens to outgoing HTTP requests.
/// </summary>
internal sealed class MicrosoftGraphAuthenticationHandler(TokenCredential credential) : DelegatingHandler
{
    private const string GraphScope = "https://graph.microsoft.com/.default";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var accessToken = await credential.GetTokenAsync(new TokenRequestContext([GraphScope]), cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Token);
        return await base.SendAsync(request, cancellationToken);
    }
}
