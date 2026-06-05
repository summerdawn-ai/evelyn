namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Adds the Apify API token to each outgoing request URI.
/// </summary>
public sealed class ApifyTokenHandler(string token) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not null)
        {
            var builder = new UriBuilder(request.RequestUri);
            string tokenQuery = $"token={Uri.EscapeDataString(token)}";
            builder.Query = string.IsNullOrWhiteSpace(builder.Query)
                ? tokenQuery
                : $"{builder.Query.TrimStart('?')}&{tokenQuery}";
            request.RequestUri = builder.Uri;
        }

        return base.SendAsync(request, cancellationToken);
    }
}
