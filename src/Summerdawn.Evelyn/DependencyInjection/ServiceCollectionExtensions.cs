using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Enrich;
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
        services.AddScoped<EmailInteractionInputBuilder>();
        services.AddScoped<LinkedInInteractionInputBuilder>();
        services.AddScoped<EventInteractionInputBuilder>();
        services.AddScoped<InteractionInputBuilder>();
        services.AddScoped<InteractionEnricher>();
        services.AddScoped<EnrichService>();
        services.AddHttpClient<LinkedInProfileEnrichmentService>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<EvelynOptions>>().Value;
            client.BaseAddress = new Uri(options.Enrichment.LinkedInProfiles.BaseUrl.TrimEnd('/') + "/");
        });

        services.AddEvelynIngestServices(configuration);

        return new EvelynServicesBuilder(services);
    }
}
