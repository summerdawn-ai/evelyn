using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

using Azure.Core;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

using Polly;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Conversion;
using Summerdawn.Evelyn.Pipeline.Import;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Provides extension methods for registering Evelyn services with <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Binds Evelyn configuration, registers the database and client infrastructure, and wires the pipeline, assistant, and federation services.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">The configuration section containing Evelyn settings.</param>
    /// <returns>The same service collection so additional services can be chained.</returns>
    public static IServiceCollection AddEvelynServices(this IServiceCollection services, IConfiguration configuration)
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
            linkedInOptions.Filter = options.Connectors.LinkedIn.Filter;
        });
        services.Configure<MicrosoftConnectorOptions>(microsoftOptions =>
        {
            microsoftOptions.UserId = options.Connectors.Microsoft.UserId;
            microsoftOptions.Credential = options.Connectors.Microsoft.Credential;
            microsoftOptions.Filter = options.Connectors.Microsoft.Filter;
        });
        services.Configure<PipelineOrchestratorOptions>(pipelineOptions =>
        {
            pipelineOptions.RunMicrosoft = !string.IsNullOrWhiteSpace(options.Connectors.Microsoft.UserId)
                && !string.IsNullOrWhiteSpace(options.Connectors.Microsoft.Credential.CredentialType);
            pipelineOptions.MicrosoftFilter = options.Connectors.Microsoft.Filter;
            pipelineOptions.RunLinkedIn = !string.IsNullOrWhiteSpace(options.Connectors.LinkedIn.UserId)
                && !string.IsNullOrWhiteSpace(options.Connectors.LinkedIn.AccessToken);
            pipelineOptions.LinkedInFilter = options.Connectors.LinkedIn.Filter;
        });
        services.Configure<AgentOptions>(agentOptions =>
        {
            agentOptions.Types = options.Agents.Types;
            agentOptions.Providers = options.Agents.Providers;
        });

        // --- Resolve the local database files from the configured data directory. ---
        string dataDirectory = options.DataDirectory;
        string rawDatabasePath = Path.Combine(dataDirectory, "raw.db");
        string derivedDatabasePath = Path.Combine(dataDirectory, "derived.db");
        string sharedDatabasePath = Path.Combine(dataDirectory, "shared.db");
        string appDatabasePath = Path.Combine(dataDirectory, "app.db");

        // --- Pull the remaining runtime settings from the bound Evelyn options object. ---
        string? apifyApiKey = options.Connectors.Apify.ApiKey;
        string apifyActor = options.Connectors.Apify.LinkedInProfileActor;
        string apifyBaseUrl = options.Connectors.Apify.BaseUrl;
        string? linkedInAccessToken = options.Connectors.LinkedIn.AccessToken;

        // --- Register database access and cache-backed profile lookup. ---
        services.AddDbContextFactory<EvelynDerivedDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(derivedDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        services.AddScoped<IEvelynRawRepository>(_ => new SqliteEvelynRawRepository(rawDatabasePath));
        services.AddScoped<IEvelynRawRepositoryForImport>(_ => new SqliteEvelynRawRepositoryForImport(rawDatabasePath));
        services.AddDbContext<EvelynSharedDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(sharedDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        // Application state lives outside the relationship graph so grants and peers stay separate from personal data.
        services.AddDbContextFactory<EvelynAppDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(appDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        // Register the live Apify client only when credentials are present; the cache wrapper is always available.
        if (!string.IsNullOrWhiteSpace(apifyApiKey))
        {
            services.AddHttpClient<ApifyLinkedInProfileClient>(client =>
                {
                    client.BaseAddress = new Uri($"{apifyBaseUrl.TrimEnd('/')}/{apifyActor}/", UriKind.Absolute);
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                })
                .AddHttpMessageHandler(() => new ApifyTokenHandler(apifyApiKey))
                .AddStandardResilienceHandler();
        }

        services.AddScoped<ILinkedInProfileClient>(serviceProvider =>
            new CachingLinkedInProfileClient(serviceProvider.GetRequiredService<EvelynSharedDbContext>(),
                innerClient: serviceProvider.GetService<ApifyLinkedInProfileClient>()));

        // --- Register the agent layer. ---
        services.AddSingleton<ChatClientFactory>();
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // Register a separate HTTP client with independent resilience for each configured provider.
        foreach (string providerKey in options.Agents.Providers.Keys)
        {
            services.AddHttpClient($"agents-{providerKey}", client => client.Timeout = Timeout.InfiniteTimeSpan)
                .AddResilienceHandler("provider", ConfigureProviderResilienceHandler);
        }

        // --- Register federation. Hosts supply IFederationContextAccessor when they support federation requests. ---
        services.AddSingleton<IFederationGrantProvider, FederationGrantProvider>();
        services.AddScoped<FederationService>();
        services.AddHttpClient<A2AClient>();

        // --- Register import service and clients. ---
        services.AddTransient<ImportService>();
        services.AddTransient<MicrosoftImportWorker>();
        services.AddTransient<LinkedInImportWorker>();

        // Resolve a connector worker only when its import is requested, so unrelated connector credentials aren't required.
        services.AddTransient<Func<MicrosoftImportWorker>>(provider => () => provider.GetRequiredService<MicrosoftImportWorker>());
        services.AddTransient<Func<LinkedInImportWorker>>(provider => () => provider.GetRequiredService<LinkedInImportWorker>());

        // Treat LinkedIn rate limits and transient 5xx responses as long-tail retries because portability exports are bursty.
        services.AddHttpClient<LinkedInDmaPageClient>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler(() => new LinkedInDmaAuthenticationHandler(
                linkedInAccessToken ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:AccessToken' configuration.")))
            .AddStandardResilienceHandler(ConfigureLongTailResilienceHandler);

        // Apply the same backoff profile to Graph because large mailbox and calendar exports also hit transient throttles.
        services.AddHttpClient<MicrosoftGraphPageClient>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<MicrosoftGraphAuthenticationHandler>()
            .AddStandardResilienceHandler(ConfigureLongTailResilienceHandler);

        // Register Microsoft connector auth.
        services.AddMicrosoftAuthentication(options.Connectors.Microsoft);

        // --- Register the assistant and pipeline services. ---
        services.AddScoped<AssistantService>();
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
        services.AddScoped<StatsService>();
        services.AddScoped<RefinementService>();
        services.AddSingleton<PipelineOrchestrator>();

        return services;
    }

    /// <summary>
    /// Registers Microsoft credentials, explicit login sessions, protected cache persistence, and Graph authentication.
    /// </summary>
    private static void AddMicrosoftAuthentication(this IServiceCollection services, MicrosoftConnectorOptions microsoft)
    {
        // Share one MSAL application across explicit login and silent token acquisition, using the configured application and tenant.
        services.AddSingleton<IPublicClientApplication>(provider =>
        {
            if (!string.Equals(microsoft.Credential.CredentialType, nameof(InteractiveLoginCredential), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Microsoft login and logout require CredentialType 'InteractiveLoginCredential'.");
            }
            if (string.IsNullOrWhiteSpace(microsoft.UserId) || !Guid.TryParse(microsoft.Credential.ClientId, out _))
            {
                throw new InvalidOperationException("Microsoft delegated authentication requires a configured mailbox and a valid application client ID.");
            }

            return PublicClientApplicationBuilder.Create(microsoft.Credential.ClientId)
                .WithAuthority(AzureCloudInstance.AzurePublic, microsoft.Credential.TenantId ?? "common")
                .WithRedirectUri("http://localhost")
                .Build();
        });

        // Isolate machine-local sessions by application, tenant, and mailbox, independently of the configured data directory.
        services.Configure<MicrosoftAuthenticationOptions>(authentication =>
        {
            string cacheIdentity = string.Join('\n', microsoft.Credential.ClientId, microsoft.Credential.TenantId ?? "common", microsoft.UserId?.ToUpperInvariant());
            authentication.UserId = microsoft.UserId ?? string.Empty;
            authentication.CacheDirectory = Path.Combine(EvelynOptions.DefaultDataDirectory, "Authentication");
            authentication.CacheName = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheIdentity)));
        });

        // Keep login, logout, selected-account binding, and silent token acquisition in one shared session.
        services.AddSingleton<MicrosoftAuthenticationSession>();

        // Supply MSAL's system-browser options for the localhost callback flow.
        services.AddSingleton<SystemWebViewOptions>();

        // Defer protected cache initialization until the session needs it, using OS-backed storage without a plaintext fallback.
        services.AddSingleton<Func<Task<MsalCacheHelper>>>(provider => () =>
        {
            var authentication = provider.GetRequiredService<IOptions<MicrosoftAuthenticationOptions>>().Value;
            Directory.CreateDirectory(authentication.CacheDirectory);
            var storage = new StorageCreationPropertiesBuilder($"{authentication.CacheName}.cache", authentication.CacheDirectory)
                .WithMacKeyChain("Summerdawn.Evelyn.Microsoft", authentication.CacheName)
                .WithLinuxKeyring("ai.summerdawn.evelyn.microsoft", MsalCacheHelper.LinuxKeyRingDefaultCollection,
                    "Evelyn Microsoft login", new KeyValuePair<string, string>("CacheName", authentication.CacheName),
                    new KeyValuePair<string, string>("Product", "Evelyn"))
                .Build();
            return MsalCacheHelper.CreateAsync(storage);
        });

        // Adapt the authenticated session to Azure's TokenCredential interface without triggering interactive login.
        services.AddSingleton<InteractiveLoginCredential>();

        // Use the session-backed credential when selected, while retaining configured Azure credentials such as client-secret authentication.
        services.AddSingleton<TokenCredential>(provider =>
            string.Equals(microsoft.Credential.CredentialType, nameof(InteractiveLoginCredential), StringComparison.OrdinalIgnoreCase)
                ? provider.GetRequiredService<InteractiveLoginCredential>()
                : microsoft.Credential.CreateCredential());

        // Attach tokens from the selected credential to outgoing Graph requests.
        services.AddTransient<MicrosoftGraphAuthenticationHandler>();
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    private static void ConfigureProviderResilienceHandler(ResiliencePipelineBuilder<HttpResponseMessage> builder)
    {
        var options = new HttpStandardResilienceOptions();
        // Twenty capped waits and twenty-one attempt timeouts must fit inside the total budget.
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(15);
        // Retain enough attempts to recover from temporary provider quota exhaustion.
        options.Retry.MaxRetryAttempts = 20;
        // Start with seconds, not millisecond-scale retries that amplify quota failures.
        options.Retry.Delay = TimeSpan.FromSeconds(2);
        // Space repeated failures progressively instead of exhausting retries in seconds.
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        // Bound later waits so recovery attempts continue within the total timeout.
        options.Retry.MaxDelay = TimeSpan.FromSeconds(30);
        // Avoid synchronized retry bursts from concurrent agent calls.
        options.Retry.UseJitter = true;
        // Ignore all retry-after headers because short retry-after hints override exponential backoff.
        options.Retry.ShouldRetryAfterHeader = false;

        // Keep the standard strategy order without a breaker that short-circuits provider throttling retries.
        builder.AddRateLimiter(options.RateLimiter)
            .AddTimeout(options.TotalRequestTimeout)
            .AddRetry(options.Retry)
            .AddTimeout(options.AttemptTimeout);
    }

    private static void ConfigureLongTailResilienceHandler(HttpStandardResilienceOptions options)
    {
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(5);
        options.Retry.MaxRetryAttempts = 20;
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        options.Retry.UseJitter = true;
        options.Retry.Delay = TimeSpan.FromSeconds(5);
        options.Retry.MaxDelay = TimeSpan.FromMinutes(5);
        options.Retry.ShouldRetryAfterHeader = true;
    }
}
