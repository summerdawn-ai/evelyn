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
}
