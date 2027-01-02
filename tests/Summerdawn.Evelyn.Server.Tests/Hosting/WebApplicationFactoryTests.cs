using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Routing;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Tests.Hosting;

public sealed class WebApplicationFactoryTests
{
    [Theory]
    [InlineData("Default", false)]
    [InlineData("PeerApi", true)]
    public async Task Build_ChatGptDefault_MapsFederationOnlyWithSeparateProvider(string federationProvider, bool enabled)
    {
        string directory = Directory.CreateTempSubdirectory("evelyn-host-tests-").FullName;
        try
        {
            string path = Path.Combine(directory, "appsettings.json");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                Evelyn = new
                {
                    DataDirectory = directory,
                    Agents = new
                    {
                        Providers = new
                        {
                            Default = new
                            {
                                Type = "Responses",
                                BaseUrl = "https://api.openai.com/v1/responses",
                                Credential = new { Type = "ChatGptLoginCredential" }
                            },
                            PeerApi = new { Type = "Responses", BaseUrl = "https://example.test/v1", Credential = new { ApiKey = "test-only" } }
                        },
                        Types = new { Federation = new { Provider = federationProvider } }
                    }
                }
            }));

            await using var app = WebApplicationFactory.Build(ServerFeatures.Api, 0, null, [path], noDefaultSettings: false, verbose: false);
            string?[] routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>().Select(endpoint => endpoint.RoutePattern.RawText?.TrimStart('/')).ToArray();

            Assert.Contains("api/a2a/card", routes);
            Assert.Equal(enabled, routes.Any(route => route?.StartsWith("api/a2a/federation", StringComparison.Ordinal) == true));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Build_DashboardDeepLink_RevalidatesHtmlAndCachesOnlyFingerprintUrls()
    {
        const string apiUrl = "https://api.example.test/";
        string pathToSettings = Path.GetTempFileName();
        try
        {
            // An explicit settings file isolates the host from local application-data settings.
            await File.WriteAllTextAsync(pathToSettings, "{}");
            await using var app = WebApplicationFactory.Build(ServerFeatures.Dashboard, 0, apiUrl, [pathToSettings], noDefaultSettings: false, verbose: false);
            app.Urls.Clear();
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartAsync();

            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            const string path = "/settings/peers/new";
            using var shell = await client.GetAsync(path);
            shell.EnsureSuccessStatusCode();
            Assert.True(shell.Headers.CacheControl?.NoCache);
            Assert.NotNull(shell.Headers.ETag);
            using var reload = new HttpRequestMessage(HttpMethod.Get, path);
            reload.Headers.IfNoneMatch.Add(shell.Headers.ETag);
            using var unchanged = await client.SendAsync(reload);
            Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);

            // Both references must resolve directly from a deep link and change when the embedded bytes change.
            string html = await shell.Content.ReadAsStringAsync();
            string[] assets = html.Split('"').Where(url => url.StartsWith("/assets/", StringComparison.Ordinal)).ToArray();
            Assert.Equal(2, assets.Length);
            foreach (string url in assets)
            {
                using var asset = await client.GetAsync(url);
                asset.EnsureSuccessStatusCode();
                Assert.Contains(asset.Headers.CacheControl!.Extensions, extension => extension.Name == "immutable");
                byte[] content = await asset.Content.ReadAsByteArrayAsync();
                Assert.Contains(Convert.ToHexString(SHA256.HashData(content)), url);
            }

            using var settings = await client.GetAsync("/appsettings.json");
            Assert.True(settings.Headers.CacheControl?.NoStore);
            using var config = JsonDocument.Parse(await settings.Content.ReadAsStringAsync());
            Assert.Equal(apiUrl, config.RootElement.GetProperty("Api").GetProperty("BaseUrl").GetString());
            await app.StopAsync();
        }
        finally
        {
            File.Delete(pathToSettings);
        }
    }
}
