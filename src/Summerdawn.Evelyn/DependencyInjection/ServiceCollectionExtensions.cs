using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using Polly;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Enrich;
using Summerdawn.Evelyn.Query;
using Summerdawn.Evelyn.Services;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure Evelyn services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds Evelyn services to the service collection with configuration from the specified section.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">The configuration section containing Evelyn settings.</param>
    /// <returns>An <see cref="EvelynServicesBuilder"/> for further configuration.</returns>
    public static EvelynServicesBuilder AddEvelynServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EvelynOptions>(configuration.GetSection("Evelyn"));

        // Bridge the existing OpenRouter:ApiKey config entry for backwards-compatibility
        // when no Evelyn:Agent:ApiKey is explicitly set.
        services.PostConfigure<EvelynOptions>(opts =>
        {
            if (string.IsNullOrWhiteSpace(opts.Agent.ApiKey) &&
                configuration["OpenRouter:ApiKey"] is { Length: > 0 } openRouterKey)
            {
                opts.Agent.ApiKey = openRouterKey;
            }

            if (string.IsNullOrWhiteSpace(opts.Enrichment.LinkedInProfiles.ApiKey) &&
                configuration["LinkdApi:ApiKey"] is { Length: > 0 } linkdApiKey)
            {
                opts.Enrichment.LinkedInProfiles.ApiKey = linkdApiKey;
            }
        });

        // The clean repository is scoped: one instance per scope (browser circuit, CLI invocation),
        // matching the lifetime convention of EF Core DbContext.
        services.AddScoped<IEvelynCleanRepository>(serviceProvider =>
            new SqliteEvelynCleanRepository(
                serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.DatabasePath,
                serviceProvider.GetRequiredService<ILogger<SqliteEvelynCleanRepository>>()));

        services.AddScoped<IEvelynDerivedRepository>(serviceProvider =>
            new SqliteEvelynDerivedRepository(
                serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.DerivedDatabasePath,
                serviceProvider.GetRequiredService<ILogger<SqliteEvelynDerivedRepository>>()));

        services.AddScoped<IEvelynSharedRepository>(serviceProvider =>
            new SqliteEvelynSharedRepository(
                serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.SharedDatabasePath,
                serviceProvider.GetRequiredService<ILogger<SqliteEvelynSharedRepository>>()));

        // AIAgentFactory is a singleton: it holds the OpenAI client and static agent configs.
        // Tool deps are resolved from the caller's scope at CreateAsync time.
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // QueryService is scoped: each scope gets its own agent instance and default session.
        services.AddScoped<QueryService>();
        services.AddScoped<EnrichmentBuildService>();
        services.AddScoped<InteractionEnrichmentService>();
        services.AddScoped<ContactComparer>();
        services.AddScoped<IContactManager, ContactManager>();
        services.AddScoped<ContactConverter>();
        services.AddScoped<ContactSeedInteractionBuilder>();
        services.AddScoped<EmailConversationSplitter>();
        services.AddScoped<EmailInteractionConverter>();
        services.AddScoped<LinkedInConversationSplitter>();
        services.AddScoped<LinkedInInteractionConverter>();
        services.AddScoped<EventInteractionConverter>();
        services.AddScoped<ConvertService>();
        services.AddScoped<InteractionFilter>();
        services.AddScoped<EmailInteractionPromptBuilder>();
        services.AddScoped<LinkedInInteractionPromptBuilder>();
        services.AddScoped<EventInteractionPromptBuilder>();
        services.AddScoped<InteractionPromptBuilder>();
        services.AddScoped<InteractionEnricher>();
        services.AddScoped<ContactPromptBuilder>();
        services.AddScoped<ContactEnricher>();
        services.AddScoped<EnrichService>();

        // Register the raw LinkdAPI HTTP client as its own concrete type to avoid a circular
        // dependency when the caching wrapper is registered as ILinkedInProfileClient.
        services.AddHttpClient<LinkdApiLinkedInProfileClient>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value;
            client.BaseAddress = new Uri(options.Enrichment.LinkedInProfiles.BaseUrl.TrimEnd('/') + "/");
        })
        .AddResilienceHandler("linkdapi", static handler =>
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

        // The caching client wraps the raw API client and is the canonical ILinkedInProfileClient.
        // The factory explicitly resolves LinkdApiLinkedInProfileClient to break the circularity that would
        // occur if CachingLinkedInProfileClient itself took ILinkedInProfileClient in its constructor.
        services.AddScoped<ILinkedInProfileClient>(sp =>
            new CachingLinkedInProfileClient(
                sp.GetRequiredService<IEvelynSharedRepository>(),
                sp.GetRequiredService<LinkdApiLinkedInProfileClient>()));

        services.AddHttpClient<LinkedInProfileEnrichmentService>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value;
            client.BaseAddress = new Uri(options.Enrichment.LinkedInProfiles.BaseUrl.TrimEnd('/') + "/");
        });

        services.AddEvelynIngestServices(configuration);

        return new EvelynServicesBuilder(services);
    }
}
