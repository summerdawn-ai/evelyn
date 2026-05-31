using System.Net.Http.Headers;

using Azure.Core;
using Azure.Identity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

using Summerdawn.Evelyn.Ingest;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Registers ingest services and download clients.
/// </summary>
internal static class IngestServiceCollectionExtensions
{
    /// <summary>
    /// Adds ingest services to the service collection.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddEvelynIngestServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<TokenCredential>(_ => new ClientSecretCredential(
            configuration["Microsoft:TenantId"]!,
            configuration["Microsoft:ClientId"]!,
            configuration["Microsoft:ClientSecret"]!));

        services.AddTransient<GraphAuthenticationHandler>();
        services.AddTransient<LinkedInRunFactory>();
        services.AddTransient<LinkedInDownloadService>();
        services.AddTransient<MicrosoftRunFactory>();
        services.AddTransient<MicrosoftDownloadService>();
        services.AddTransient<IngestImportService>();

        services.AddHttpClient<LinkedInDownloader>((serviceProvider, client) =>
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    serviceProvider.GetRequiredService<IConfiguration>()["LinkedIn:AccessToken"]);
                client.DefaultRequestHeaders.Add("Linkedin-Version", "202312");
                client.DefaultRequestHeaders.Add("X-Restli-Protocol-Version", "2.0.0");
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddResilienceHandler("linkedin", static handler =>
            {
                handler.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 20,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromSeconds(5),
                    MaxDelay = TimeSpan.FromMinutes(5),
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .HandleResult(static response =>
                            response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ||
                            (int)response.StatusCode >= 500),
                });
            });

        services.AddHttpClient<MicrosoftDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<GraphAuthenticationHandler>()
            .AddResilienceHandler("graph", static handler =>
            {
                handler.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 20,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromSeconds(5),
                    MaxDelay = TimeSpan.FromMinutes(5),
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .HandleResult(static response =>
                            response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ||
                            (int)response.StatusCode >= 500),
                });
            });

        return services;
    }
}
