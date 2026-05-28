using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Services.Configuration;
using Summerdawn.Evelyn.Services.Data;

namespace Summerdawn.Evelyn.Services.DependencyInjection;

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
        });

        // The repository is a singleton: one connection-factory wrapper per process,
        // opening a fresh connection per query.
        services.AddSingleton<IEvelynQueryRepository, SqliteEvelynQueryRepository>();

        // AgentService is scoped: each scope (browser circuit, CLI invocation) gets
        // its own agent instance with isolated session state.
        services.AddScoped<AgentService>();

        return new EvelynServicesBuilder(services);
    }
}
