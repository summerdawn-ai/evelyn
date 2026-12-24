using System.Security.Claims;
using System.Threading.RateLimiting;

using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Authorization;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Api.Protocols;
using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.DependencyInjection;

/// <summary>
/// Registers the services required to host Evelyn's web API surfaces.
/// </summary>
public static class ServiceCollectionExtensions
{
    internal const string FederationRateLimitPolicy = "FederationRateLimit";

    /// <summary>
    /// Adds REST, AG-UI, A2A, MCP, authentication, and federation HTTP services.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">The host configuration containing API settings.</param>
    /// <returns>The same service collection so additional services can be chained.</returns>
    public static IServiceCollection AddEvelynApi(this IServiceCollection services, IConfiguration configuration)
    {
        // Load authentication settings from configuration.
        var authenticationOptions = configuration.GetSection("Authentication").Get<AuthenticationSection>() ?? new AuthenticationSection();
        if (authenticationOptions.Mode == AuthenticationMode.ApiKey && string.IsNullOrWhiteSpace(authenticationOptions.ApiKey))
        {
            throw new InvalidOperationException("Authentication:ApiKey must be configured when Authentication:Mode is ApiKey.");
        }

        // Register REST API controllers.
        services.AddControllers();

        // Register CORS.
        services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

        // Register API-key authentication, with separate policies for user vs. federation callers.
        services.AddAuthentication()
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(EvelynAuthenticationSchemes.ApiKey,
                options => options.ApiKey = authenticationOptions.ApiKey)
            .AddScheme<ApiKeyAuthenticationOptions, FederationApiKeyAuthenticationHandler>(EvelynAuthenticationSchemes.FederationApiKey, _ => { });

        // Register a rate limiter for federation callers with per-grant quotas to control agent cost.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(FederationRateLimitPolicy, context =>
            {
                string partitionKey = context.User.FindFirstValue(FederationAuthenticationDefaults.FederationGrantIdClaimType)!;

                return RateLimitPartition.Get(
                    partitionKey,
                    _ => RateLimiter.CreateChained(
                        new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            SegmentsPerWindow = 60,
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        }),
                        new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                        {
                            PermitLimit = 100,
                            Window = TimeSpan.FromHours(1),
                            SegmentsPerWindow = 60,
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        })));
            });
        });

        // Register authorization policies for user and federation callers, but
        // permit anonymous user access when normal API authentication is disabled.
        services.AddAuthorization(authenticationOptions.Mode == AuthenticationMode.ApiKey);

        // Register HTTP context to supply both the authenticated federation grant and the session isolation key.
        services.AddHttpContextAccessor();
        services.AddSingleton<HttpFederationContextAccessor>();
        services.AddSingleton<IFederationContextAccessor>(sp => sp.GetRequiredService<HttpFederationContextAccessor>());
        services.AddSingleton<AgentIsolationKeyProvider>(sp => sp.GetRequiredService<HttpFederationContextAccessor>());

        // Register the owner assistant and its session store for AG-UI and A2A.
#pragma warning disable MAAI001 // Agent Framework session storage is experimental.
        var assistantAgentBuilder = services.AddAIAgent(AgentKeys.Assistant, static (serviceProvider, key) =>
            serviceProvider.GetRequiredService<IAIAgentFactory>().CreateAsync(key, serviceProvider).GetAwaiter().GetResult());
        assistantAgentBuilder.WithSessionStore(static (sp, _) => sp.GetRequiredService<AgentSessionStore>());

        // Register the restricted federation agent used by external callers on the separate federation endpoint.
        var federationAgentBuilder = services.AddAIAgent(AgentKeys.Federation, static (serviceProvider, key) =>
            serviceProvider.GetRequiredService<IAIAgentFactory>().CreateAsync(key, serviceProvider).GetAwaiter().GetResult());
        federationAgentBuilder.WithSessionStore(static (sp, _) => sp.GetRequiredService<AgentSessionStore>());
#pragma warning restore MAAI001

        // Add AG-UI server.
        services.AddAGUIServer();

        // Add A2A servers for the assistant agent and the restricted federation agent.
        assistantAgentBuilder.AddA2AServer();
        federationAgentBuilder.AddA2AServer();

        // Add an MCP server exposing the assistant agent as a single natural-language tool.
        services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools([McpToolFactory.CreateAskAgent()]);

        return services;
    }

    private static IServiceCollection AddAuthorization(this IServiceCollection services, bool userAuthenticationEnabled)
    {
        var authorizationBuilder = services.AddAuthorizationBuilder();
        if (userAuthenticationEnabled)
        {
            authorizationBuilder.AddPolicy(
                EvelynAuthorizationPolicies.Default,
                new AuthorizationPolicyBuilder(EvelynAuthenticationSchemes.ApiKey).RequireAuthenticatedUser().Build());
        }

        authorizationBuilder.AddPolicy(
            EvelynAuthorizationPolicies.Federation,
            new AuthorizationPolicyBuilder(EvelynAuthenticationSchemes.FederationApiKey).RequireAuthenticatedUser().Build());

        return services;
    }
}
