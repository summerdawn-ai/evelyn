using System.ClientModel.Primitives;
using System.Net.Http.Headers;
using System.Text;

using Azure.Core;

using Microsoft.Agents.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

using Polly;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Database.Graph;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Conversion;
using Summerdawn.Evelyn.Pipeline.Import;
using Summerdawn.Evelyn.Pipeline.Refinement;
using Summerdawn.Evelyn.Security;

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
        // --- Bind section-shaped configuration once, then map it to the runtime options consumed by services. ---
        var settings = configuration.GetSection("Evelyn").GetEvelynSection();
        services.Configure<RefinementServiceOptions>(refinementOptions =>
        {
            refinementOptions.MaxConcurrentWorkers = settings.Pipeline.MaxConcurrentWorkers;
        });
        services.Configure<ContactPromptBuilderOptions>(rollupOptions =>
        {
            if (settings.Pipeline.FullRollupIntervalDays is int days)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(days);
                rollupOptions.FullRollupIntervalDays = days;
            }
        });
        services.Configure<UserIdentityHelperOptions>(userIdentityOptions =>
        {
            userIdentityOptions.User = settings.User;
        });
        services.Configure<LinkedInConnectorOptions>(linkedInOptions =>
        {
            linkedInOptions.UserId = settings.Connectors.LinkedIn.UserId;
            linkedInOptions.Credential = settings.Connectors.LinkedIn.Credential;
            linkedInOptions.Filter = settings.Connectors.LinkedIn.Filter;
        });
        services.Configure<MicrosoftConnectorOptions>(microsoftOptions =>
        {
            microsoftOptions.UserId = settings.Connectors.Microsoft.UserId;
            microsoftOptions.Credential = settings.Connectors.Microsoft.Credential;
            microsoftOptions.Filter = settings.Connectors.Microsoft.Filter;
        });
        services.Configure<PipelineOrchestratorOptions>(pipelineOptions =>
        {
            pipelineOptions.RunMicrosoft = !string.IsNullOrWhiteSpace(settings.Connectors.Microsoft.UserId)
                && !string.IsNullOrWhiteSpace(settings.Connectors.Microsoft.Credential.Type);
            pipelineOptions.MicrosoftFilter = settings.Connectors.Microsoft.Filter;
            pipelineOptions.RunLinkedIn = !string.IsNullOrWhiteSpace(settings.Connectors.LinkedIn.UserId);
            pipelineOptions.LinkedInFilter = settings.Connectors.LinkedIn.Filter;
        });
        services.Configure<AgentFactoryOptions>(agentOptions =>
        {
            agentOptions.Types = settings.Agents.Types;
            agentOptions.Providers = settings.Agents.Providers;
            agentOptions.McpServers = settings.Agents.McpServers;
        });

        // --- Resolve the local database files from the configured data directory. ---
        string dataDirectory = settings.DataDirectory;
        string rawDatabasePath = Path.Combine(dataDirectory, "raw.db");
        string graphDatabasePath = Path.Combine(dataDirectory, "graph.db");
        string appDatabasePath = Path.Combine(dataDirectory, "app.db");

        // --- Register database access. ---
        services.AddDbContextFactory<EvelynGraphDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(graphDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        services.AddScoped<IEvelynRawRepository>(_ => new SqliteEvelynRawRepository(rawDatabasePath));
        services.AddScoped<IEvelynRawRepositoryForImport>(_ => new SqliteEvelynRawRepositoryForImport(rawDatabasePath));
        services.AddScoped<IEvelynRawRepositoryForCleanup>(_ => new SqliteEvelynRawRepositoryForCleanup(rawDatabasePath));

        // Application state lives outside the relationship graph so grants and peers stay separate from personal data.
        services.AddDbContextFactory<EvelynAppDbContext>((_, optionsBuilder) => optionsBuilder
            .UseSqlite(BuildSqliteConnectionString(appDatabasePath),
                sqliteBuilder => sqliteBuilder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        // --- Register the agent layer. ---
        services.AddSingleton<ChatClientFactory>();
        services.AddHttpClient("mcp");
        services.AddSingleton<IMcpToolRegistry, McpToolRegistry>();
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // Register a separate HTTP client with independent resilience for each configured provider.
        foreach (string providerKey in settings.Agents.Providers.Keys)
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
            .AddHttpMessageHandler<LinkedInDmaAuthenticationHandler>()
            .AddStandardResilienceHandler(ConfigureLongTailResilienceHandler);

        // Apply the same backoff profile to Graph because large mailbox and calendar exports also hit transient throttles.
        services.AddHttpClient<MicrosoftGraphPageClient>(client =>
            {
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddHttpMessageHandler<MicrosoftGraphAuthenticationHandler>()
            .AddStandardResilienceHandler(ConfigureLongTailResilienceHandler);

        // --- Register authentication and credential storage for connectors and providers. ---
        services.AddEvelynAuthentication();

        // --- Register the assistant and pipeline services. ---
#pragma warning disable MAAI001 // Agent Framework session storage is experimental.
        services.AddSingleton<AgentSessionStore, ConversationSessionAdapter>();
#pragma warning restore MAAI001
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
        services.AddScoped<CleanupService>();
        services.AddSingleton<PipelineOrchestrator>();

        return services;
    }

    /// <summary>
    /// Registers authentication services for connectors and model providers along with their shared credential store.
    /// </summary>
    private static void AddEvelynAuthentication(this IServiceCollection services)
    {
        // Connectors and model providers share the same database and OS protection.
        services.AddSingleton<CredentialStore>();
        services.AddSingleton<CredentialProtection>();

        // Windows protection operates on database bytes; Linux/macOS use their OS secret service.
        // The keyring or Keychain holds the payload; the temporary cache path only satisfies the storage API.
        services.AddSingleton<Func<CredentialEntity, Storage>>(_ => credential =>
        {
            string secretName = Guid.Parse(Encoding.UTF8.GetString(credential.Value)).ToString("N");
            var properties = new StorageCreationPropertiesBuilder($"{secretName}.cache", Path.GetTempPath())
                .WithMacKeyChain($"Summerdawn.Evelyn.{credential.Key}", secretName)
                .WithLinuxKeyring($"ai.summerdawn.evelyn.{credential.Key.ToLowerInvariant()}", MsalCacheHelper.LinuxKeyRingDefaultCollection,
                    $"Evelyn {credential.Key} login", new KeyValuePair<string, string>("CacheName", secretName),
                    new KeyValuePair<string, string>("Product", "Evelyn"))
                .Build();
            return Storage.Create(properties);
        });

        // Bind each policy to its provider name so the shared session retrieves the correct account on every request.
        services.AddHttpClient(nameof(ChatGptAuthenticationSession));
        services.AddSingleton<ChatGptAuthenticationSession>();
        services.AddSingleton<Func<string, AuthenticationPolicy>>(provider =>
            name => new ChatGptAuthenticationPolicy(name, provider.GetRequiredService<ChatGptAuthenticationSession>()));

        // Share one MSAL application across explicit login and silent token acquisition, using the configured application and tenant.
        services.AddSingleton<IPublicClientApplication>(provider =>
        {
            var microsoft = provider.GetRequiredService<IOptions<MicrosoftConnectorOptions>>().Value;
            if (!string.Equals(microsoft.Credential.Type, nameof(InteractiveLoginCredential), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Microsoft login and logout require credential type 'InteractiveLoginCredential'.");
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

        services.AddSingleton<MicrosoftGraphAuthenticationSession>();

        // Supply MSAL's system-browser options for the localhost callback flow.
        services.AddSingleton<SystemWebViewOptions>();

        // Adapt the authenticated session to Azure's TokenCredential interface without triggering interactive login.
        services.AddSingleton<InteractiveLoginCredential>();

        // Use the session-backed credential when selected, while retaining configured Azure credentials such as client-secret authentication.
        services.AddSingleton<TokenCredential>(provider =>
        {
            var credential = provider.GetRequiredService<IOptions<MicrosoftConnectorOptions>>().Value.Credential;
            return string.Equals(credential.Type, nameof(InteractiveLoginCredential), StringComparison.OrdinalIgnoreCase)
                ? provider.GetRequiredService<InteractiveLoginCredential>()
                : credential.CreateCredential();
        });

        // Attach tokens from the selected credential to outgoing Graph requests.
        services.AddTransient<MicrosoftGraphAuthenticationHandler>();

        // Authorization codes are single-use. Never forward them to a redirect or retry the exchange.
        services.AddHttpClient<LinkedInAuthenticationSession>(client => client.Timeout = TimeSpan.FromSeconds(35))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();

        // Attach LinkedIn authentication tokens to outgoing DMA API requests.
        services.AddTransient<LinkedInDmaAuthenticationHandler>();
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    internal static void ConfigureProviderResilienceHandler(ResiliencePipelineBuilder<HttpResponseMessage> builder)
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
