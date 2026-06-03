using System.Net;
using System.Text;

using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class LinkdApiLinkedInProfileClientTests
{
    [Fact]
    public async Task GetProfileAsync_MapsProviderPayloadToNormalizedResult()
    {
        using var httpClient = new HttpClient(
            new StubHttpMessageHandler(
                _ => Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """
                            {
                              "data": {
                                "headline": "Founder",
                                "summary": "Builds applied AI products.",
                                "geo": { "full": "Berlin, Germany" },
                                "industry": { "name": "Software" },
                                "position": [
                                  {
                                    "companyName": "Example GmbH",
                                    "title": "Founder",
                                    "description": "Leading product work.",
                                    "locationName": "Berlin",
                                    "startEndDate": {
                                      "start": { "year": 2022, "month": 1 }
                                    }
                                  }
                                ]
                              }
                            }
                            """,
                            Encoding.UTF8,
                            "application/json")
                    })))
        {
            BaseAddress = new Uri("https://linkdapi.test/")
        };

        var options = Options.Create(
            new EvelynOptions
            {
                Enrichment = new EnrichmentOptions
                {
                    LinkedInProfiles = new LinkedInProfileOptions
                    {
                        ApiKey = "test-key"
                    }
                }
            });

        var client = new LinkdApiLinkedInProfileClient(httpClient, options);

        var result = await client.GetProfileAsync("https://www.linkedin.com/in/alice-example/");

        Assert.NotNull(result);
        Assert.Equal("LinkdApi", result.SourceKind);
        Assert.NotNull(result.Profile);
        Assert.Equal("Founder", result.Profile.Headline);
        Assert.Equal("Builds applied AI products.", result.Profile.Summary);
        Assert.Equal("Berlin, Germany", result.Profile.Location);
        Assert.Equal("Software", result.Profile.Industry);
        Assert.Single(result.Profile.Positions);
        Assert.Equal("Example GmbH", result.Profile.Positions[0].CompanyName);
        Assert.Equal("2022-01", result.Profile.Positions[0].StartedOn);
        Assert.Contains("\"headline\": \"Founder\"", result.RawResponseJson);
    }

    [Fact]
    public async Task GetProfileAsync_ReturnsNonNullTombstoneWhenApiReportsStatus404()
    {
        using var httpClient = new HttpClient(
            new StubHttpMessageHandler(
                _ => Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """
                            {
                              "status": 404,
                              "data": null
                            }
                            """,
                            Encoding.UTF8,
                            "application/json")
                    })))
        {
            BaseAddress = new Uri("https://linkdapi.test/")
        };

        var options = Options.Create(
            new EvelynOptions
            {
                Enrichment = new EnrichmentOptions
                {
                    LinkedInProfiles = new LinkedInProfileOptions
                    {
                        ApiKey = "test-key"
                    }
                }
            });

        var client = new LinkdApiLinkedInProfileClient(httpClient, options);

        var result = await client.GetProfileAsync("https://www.linkedin.com/in/ghost-profile/");

        // A 404-in-envelope should return a non-null tombstone so callers can cache it.
        Assert.NotNull(result);
        Assert.Null(result.Profile);
        Assert.Equal("LinkdApi", result.SourceKind);
        Assert.Contains("\"status\": 404", result.RawResponseJson);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request);
    }
}
