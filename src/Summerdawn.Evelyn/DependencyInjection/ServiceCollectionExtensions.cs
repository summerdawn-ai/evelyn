using System.ClientModel;
using System.Net;
using System.Net.Http.Headers;

using Azure.Core;
using Azure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

using OpenAI;

using Polly;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Enrich;
using Summerdawn.Evelyn.Ingest;
using Summerdawn.Evelyn.Query;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Provides extension methods for registering Evelyn services with <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds Evelyn services to the service collection with configuration from the specified section.
    /// </summary>
    /// <param name="services">
    /// The service collection to add services to.
    /// </param>
    /// <param name="configuration">
    /// The configuration section containing Evelyn settings.
    /// </param>
    /// <returns>
    /// An <see cref="EvelynServicesBuilder"/> for further configuration.
    /// </returns>
    public static EvelynServicesBuilder AddEvelynServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // --- Bind Evelyn configuration once so option defaults remain the single source of truth. ---
        var options = configuration.GetSection("Evelyn").Get<EvelynOptions>() ?? new EvelynOptions();

        // --- Resolve the three local database files from the configured data directory. ---
        string dataDirectory = options.DataDirectory;
        string rawDatabasePath = Path.Combine(dataDirectory, "raw.db");
        string derivedDatabasePath = Path.Combine(dataDirectory, "derived.db");
        string sharedDatabasePath = Path.Combine(dataDirectory, "shared.db");

        // --- Pull the remaining runtime settings from the bound Evelyn options object. ---
        string agentBaseUrl = options.Agents.BaseUrl;
        string? agentApiKey = options.Agents.ApiKey;
        string? apifyApiKey = options.Connectors.Apify.ApiKey;
        string apifyActor = options.Connectors.Apify.LinkedInProfileActor;
        string apifyBaseUrl = options.Connectors.Apify.BaseUrl;
        string? linkedInAccessToken = options.Connectors.LinkedIn.AccessToken;

        // --- Register database access and cache-backed profile lookup. ---
        services.AddDbContext<EvelynDerivedDbContext>((_, optionsBuilder) =>
            optionsBuilder.UseSqlite(BuildSqliteConnectionString(derivedDatabasePath)));
        services.AddScoped<IEvelynRawRepository>(_ => new SqliteEvelynRawRepository(rawDatabasePath));
        services.AddScoped<Func<string?, IEvelynRawRepository>>(serviceProvider => databasePath =>
            databasePath is null
                ? serviceProvider.GetRequiredService<IEvelynRawRepository>()
                : new SqliteEvelynRawRepository(databasePath));
        services.AddDbContext<EvelynSharedDbContext>((_, optionsBuilder) =>
            optionsBuilder.UseSqlite(BuildSqliteConnectionString(sharedDatabasePath)));

        if (!string.IsNullOrWhiteSpace(apifyApiKey))
        {
            services.AddHttpClient<ApifyLinkedInProfileClient>(client =>
                {
                    client.BaseAddress = new Uri(
                        $"{apifyBaseUrl.TrimEnd('/')}/{apifyActor}/",
                        UriKind.Absolute);
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                })
                .AddHttpMessageHandler(() => new ApifyTokenHandler(apifyApiKey));
        }

        services.AddScoped<ILinkedInProfileClient>(serviceProvider =>
            new CachingLinkedInProfileClient(
                serviceProvider.GetRequiredService<EvelynSharedDbContext>(),
                innerClient: serviceProvider.GetService<ApifyLinkedInProfileClient>()));

        // --- Register the agent layer. ---
        services.AddSingleton(_ =>
        {
            if (string.IsNullOrWhiteSpace(agentApiKey))
            {
                throw new InvalidOperationException(
                    "No API key found for Evelyn agents. Set 'Evelyn:Agents:ApiKey' in configuration.");
            }

            return new OpenAIClient(
                new ApiKeyCredential(agentApiKey),
                new OpenAIClientOptions { Endpoint = new Uri(agentBaseUrl) });
        });
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // --- Register ingest clients, auth, and retry policies. ---
        services.AddSingleton<TokenCredential>(_ => CreateMicrosoftTokenCredential(options));
        services.AddTransient<GraphAuthenticationHandler>();
        services.AddTransient<LinkedInRunFactory>();
        services.AddTransient<LinkedInDownloadService>();
        services.AddTransient<MicrosoftRunFactory>();
        services.AddTransient<MicrosoftDownloadService>();
        services.AddTransient<IngestImportService>();
        services.AddHttpClient<LinkedInDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler(() => new LinkedInAuthenticationHandler(
                linkedInAccessToken ?? throw new InvalidOperationException(
                    "Missing 'Evelyn:Connectors:LinkedIn:AccessToken' configuration.")))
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
                            response.StatusCode == HttpStatusCode.TooManyRequests ||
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
                            response.StatusCode == HttpStatusCode.TooManyRequests ||
                            (int)response.StatusCode >= 500),
                });
            });

        // --- Register the convert, enrich, and query pipeline services. ---
        services.AddScoped<QueryService>();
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

        return new EvelynServicesBuilder(services);
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    private static TokenCredential CreateMicrosoftTokenCredential(EvelynOptions options)
    {
        string? tenantId = options.Connectors.Microsoft.TenantId;
        string? clientId = options.Connectors.Microsoft.ClientId;
        string? clientSecret = options.Connectors.Microsoft.ClientSecret;

        if (string.IsNullOrWhiteSpace(tenantId) ||
            string.IsNullOrWhiteSpace(clientId) ||
            string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new InvalidOperationException(
                "Missing Microsoft connector configuration. Set 'Evelyn:Connectors:Microsoft:TenantId', " +
                "'Evelyn:Connectors:Microsoft:ClientId', and 'Evelyn:Connectors:Microsoft:ClientSecret'.");
        }

        return new ClientSecretCredential(tenantId, clientId, clientSecret);
    }
}
