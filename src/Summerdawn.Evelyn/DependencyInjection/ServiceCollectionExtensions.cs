using System.Net.Http.Headers;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;
using Summerdawn.Evelyn.Enrich;
using Summerdawn.Evelyn.Query;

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

        services.AddDbContext<EvelynDerivedDbContext>((serviceProvider, optionsBuilder) =>
            optionsBuilder.UseSqlite(
                BuildSqliteConnectionString(
                    serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.DerivedDatabasePath)));

        services.AddScoped<IEvelynRawRepository>(serviceProvider =>
            new SqliteEvelynRawRepository(
                serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.Enrichment.RawDatabasePath));

        if (configuration.GetSection("Evelyn:Connectors:LinkedInProfile").Exists() &&
            string.Equals(configuration["Evelyn:Connectors:LinkedInProfile:Provider"], "Apify", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(configuration["Evelyn:Connectors:LinkedInProfile:Apify:BaseUrl"]))
        {
            services.AddHttpClient<ApifyLinkedInProfileClient>((serviceProvider, client) =>
            {
                var connectorOptions = serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.Connectors.LinkedInProfile.Apify;
                client.BaseAddress = BuildLinkedInProfileConnectorUri(connectorOptions.BaseUrl!);
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            });
        }
        services.AddDbContext<EvelynSharedDbContext>((serviceProvider, optionsBuilder) =>
            optionsBuilder.UseSqlite(
                BuildSqliteConnectionString(
                    serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value.SharedDatabasePath)));
        services.AddScoped<ILinkedInProfileClient>(serviceProvider =>
            new CachingLinkedInProfileClient(
                serviceProvider.GetRequiredService<EvelynSharedDbContext>(),
                innerClient: serviceProvider.GetService<ApifyLinkedInProfileClient>()));

        // AIAgentFactory is a singleton: it holds the OpenAI client and static agent configs.
        // Tool deps are resolved from the caller's scope at CreateAsync time.
        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        // QueryService is scoped: each scope gets its own agent instance and default session.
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

        services.AddEvelynIngestServices(configuration);

        return new EvelynServicesBuilder(services);
    }

    private static Uri BuildLinkedInProfileConnectorUri(string baseUrl)
    {
        string normalizedBaseUrl = baseUrl.EndsWith("/", StringComparison.Ordinal)
            ? baseUrl
            : $"{baseUrl}/";

        normalizedBaseUrl = normalizedBaseUrl.Replace("/actors/", "/acts/", StringComparison.OrdinalIgnoreCase);

        return new Uri(normalizedBaseUrl, UriKind.Absolute);
    }

    private static string BuildSqliteConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";
}
