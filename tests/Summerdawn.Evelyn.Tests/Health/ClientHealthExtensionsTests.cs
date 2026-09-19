using System.Net;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Health;

namespace Summerdawn.Evelyn.Tests.Health;

public sealed class ClientHealthExtensionsTests
{
    [Fact]
    public async Task CheckHealthAsync_MicrosoftGraph_RequestsOneContactsPage()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """{"value":[]}""");
        var client = new MicrosoftGraphPageClient(new HttpClient(handler), NullLogger<MicrosoftGraphPageClient>.Instance);

        await client.CheckHealthAsync("user@example.com");

        Assert.NotNull(handler.RequestUri);
        Assert.Contains("/users/user%40example.com/contacts", handler.RequestUri.AbsoluteUri);
        Assert.Contains("$top=1", handler.RequestUri.Query);
    }

    [Fact]
    public async Task CheckHealthAsync_LinkedIn_AcceptsAnEmptyExportResponse()
    {
        var client = new LinkedInDmaPageClient(new HttpClient(new RecordingHttpMessageHandler(HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        await client.CheckHealthAsync();
    }

    [Fact]
    public async Task CheckHealthAsync_Apify_RequestsTheAuthenticatedAccountEndpoint()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, "{}");
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.apify.com/v2/actors/example/", UriKind.Absolute),
        };
        var client = new ApifyLinkedInProfileClient(httpClient, NullLogger<ApifyLinkedInProfileClient>.Instance);

        await client.CheckHealthAsync();

        Assert.Equal("https://api.apify.com/v2/users/me", handler.RequestUri?.AbsoluteUri);
    }

    private sealed class RecordingHttpMessageHandler(HttpStatusCode statusCode, string content) : HttpMessageHandler
    {
        internal Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content),
            });
        }
    }
}
