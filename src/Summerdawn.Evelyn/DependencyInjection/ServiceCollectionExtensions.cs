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
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Import;
using Summerdawn.Evelyn.Orchestration;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Provides extension methods for registering Evelyn services with <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Binds Evelyn configuration, registers the database and client infrastructure, and wires the download, import, conversion, refinement, and query services.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">The configuration section containing Evelyn settings.</param>
    /// <returns>An <see cref="EvelynServicesBuilder"/> that can apply additional Evelyn-specific registration.</returns>
    public static EvelynServicesBuilder AddEvelynServices(this IServiceCollection services, IConfiguration configuration)
    {
        // --- Bind Evelyn configuration once so option defaults remain the single source of truth. ---
        var options = configuration.GetSection("Evelyn").Get<EvelynOptions>() ?? new EvelynOptions();
        services.Configure<RefinementServiceOptions>(refinementOptions =>
        {
            refinementOptions.MaxConcurrentWorkers = options.Refinement.MaxConcurrentWorkers;
        });
        services.Configure<UserIdentityHelperOptions>(userIdentityOptions =>
        {
            userIdentityOptions.User = options.User;
        });
        services.Configure<LinkedInConnectorOptions>(linkedInOptions =>
        {
            linkedInOptions.UserId = options.Connectors.LinkedIn.UserId;
            linkedInOptions.AccessToken = options.Connectors.LinkedIn.AccessToken;
        });
        services.Configure<MicrosoftConnectorOptions>(microsoftOptions =>
        {
            microsoftOptions.TenantId = options.Connectors.Microsoft.TenantId;
            microsoftOptions.UserId = options.Connectors.Microsoft.UserId;
            microsoftOptions.ClientId = options.Connectors.Microsoft.ClientId;
            microsoftOptions.ClientSecret = options.Connectors.Microsoft.ClientSecret;
        });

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
        services.AddDbContext<EvelynDerivedDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(derivedDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        services.AddScoped<IEvelynRawRepository>(_ => new SqliteEvelynRawRepository(rawDatabasePath));
        services.AddScoped<IEvelynRawRepositoryForImport>(_ => new SqliteEvelynRawRepositoryForImport(rawDatabasePath));
        services.AddDbContext<EvelynSharedDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(sharedDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        if (!string.IsNullOrWhiteSpace(apifyApiKey))
        {
            // Register the live Apify client only when credentials are present; the cache wrapper is always available.
            services.AddHttpClient<ApifyLinkedInProfileClient>(client =>
                {
                    client.BaseAddress = new Uri($"{apifyBaseUrl.TrimEnd('/')}/{apifyActor}/", UriKind.Absolute);
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                })
                .AddHttpMessageHandler(() => new ApifyTokenHandler(apifyApiKey));
        }

        services.AddScoped<ILinkedInProfileClient>(serviceProvider =>
            new CachingLinkedInProfileClient(serviceProvider.GetRequiredService<EvelynSharedDbContext>(),
                innerClient: serviceProvider.GetService<ApifyLinkedInProfileClient>()));

        // --- Register the agent layer. ---
        services.AddSingleton(_ =>
        {
            if (string.IsNullOrWhiteSpace(agentApiKey))
            {
                throw new InvalidOperationException("No API key found for Evelyn agents. Set 'Evelyn:Agents:ApiKey' in configuration.");
            }

            return new OpenAIClient(new ApiKeyCredential(agentApiKey),
                new OpenAIClientOptions { Endpoint = new Uri(agentBaseUrl) });
        });
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // --- Register import/download clients, auth, and retry policies. ---
        services.AddSingleton<TokenCredential>(_ => CreateMicrosoftTokenCredential(options));
        services.AddTransient<MicrosoftGraphAuthenticationHandler>();
        services.AddTransient<DownloadService>();
        services.AddTransient<MicrosoftRunFactory>();
        services.AddTransient<LinkedInRunFactory>();
        services.AddTransient<ImportService>();
        services.AddTransient<DirectImportService>();
        services.AddTransient<MicrosoftDirectImportWorker>();
        services.AddTransient<LinkedInDirectImportWorker>();
        services.AddHttpClient<LinkedInDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler(() => new LinkedInDmaAuthenticationHandler(
                linkedInAccessToken ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:AccessToken' configuration.")))
            .AddResilienceHandler("linkedin-legacy-download", static handler =>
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
                        .HandleResult(static response => response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500),
                });
            });

        services.AddHttpClient<MicrosoftDownloader>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<MicrosoftGraphAuthenticationHandler>()
            .AddResilienceHandler("graph-legacy-download", static handler =>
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
                        .HandleResult(static response => response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500),
                });
            });

        // Treat LinkedIn rate limits and transient 5xx responses as long-tail retries because portability exports are bursty.
        services.AddHttpClient<LinkedInDmaPageClient>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler(() => new LinkedInDmaAuthenticationHandler(
                linkedInAccessToken ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:AccessToken' configuration.")))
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
                        .HandleResult(static response => response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500),
                });
            });

        // Apply the same backoff profile to Graph because large mailbox and calendar exports also hit transient throttles.
        services.AddHttpClient<MicrosoftGraphPageClient>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<MicrosoftGraphAuthenticationHandler>()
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
                        .HandleResult(static response => response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500),
                });
            });

        // --- Register the conversion, refinement, and query pipeline services. ---
        services.AddScoped<QueryService>();
        services.AddSingleton<IUserIdentityHelper, UserIdentityHelper>();
        services.AddSingleton<IInteractionFilter, InteractionFilter>();
        services.AddScoped<IContactManager, ContactManager>();
        services.AddScoped<MicrosoftContactConversionProcessor>();
        services.AddScoped<MicrosoftContactConversionWorker>();
        services.AddScoped<LinkedInConnectionConversionProcessor>();
        services.AddScoped<LinkedInConnectionConversionWorker>();
        services.AddScoped<MicrosoftEmailConversationSplitter>();
        services.AddScoped<MicrosoftEmailConversionProcessor>();
        services.AddScoped<MicrosoftEmailConversionWorker>();
        services.AddScoped<LinkedInConversationSplitter>();
        services.AddScoped<LinkedInConversationConversionProcessor>();
        services.AddScoped<LinkedInConversationConversionWorker>();
        services.AddScoped<MicrosoftEventConversionProcessor>();
        services.AddScoped<MicrosoftEventConversionWorker>();
        services.AddScoped<ConversionService>();
        services.AddScoped<InteractionFilteringProcessor>();
        services.AddScoped<EmailInteractionPromptBuilder>();
        services.AddScoped<LinkedInInteractionPromptBuilder>();
        services.AddScoped<EventInteractionPromptBuilder>();
        services.AddScoped<InteractionPromptBuilder>();
        services.AddScoped<IInteractionRawContentLoader, InteractionRawContentLoader>();
        services.AddScoped<InteractionEnrichmentProcessor>();
        services.AddScoped<ContactPromptBuilder>();
        services.AddScoped<IContactEnrichmentProcessor, ContactEnrichmentProcessor>();
        services.AddScoped<IContactAttributionProcessor, ContactAttributionProcessor>();
        services.AddScoped<IContactRollupProcessor, ContactRollupProcessor>();
        services.AddScoped<IContactDeduplicationProcessor, ContactDeduplicationProcessor>();
        services.AddScoped<ContactEnrichmentWorker>();
        services.AddScoped<ContactAttributionWorker>();
        services.AddScoped<ContactRollupWorker>();
        services.AddScoped<ContactDeduplicationWorker>();
        services.AddScoped<RefinementService>();

        return new EvelynServicesBuilder(services);
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    private static TokenCredential CreateMicrosoftTokenCredential(EvelynOptions options)
    {
        string? tenantId = options.Connectors.Microsoft.TenantId;
        string? clientId = options.Connectors.Microsoft.ClientId;
        string? clientSecret = options.Connectors.Microsoft.ClientSecret;

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new InvalidOperationException(
                "Missing Microsoft connector configuration. Set 'Evelyn:Connectors:Microsoft:TenantId', " +
                "'Evelyn:Connectors:Microsoft:ClientId', and 'Evelyn:Connectors:Microsoft:ClientSecret'.");
        }

        return new ClientSecretCredential(tenantId, clientId, clientSecret);
    }
}
