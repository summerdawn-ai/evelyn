using System.Security.Claims;
using System.Threading.RateLimiting;

using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Authorization;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Api.Protocols;
using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Assistant;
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

        // Register federation context accessor from HTTP context.
        services.AddHttpContextAccessor();
        services.AddSingleton<IFederationContextAccessor, HttpFederationContextAccessor>();

        services.AddMemoryCache();
        services.AddSingleton<IInteractionWriteAccess, HttpInteractionWriteAccess>();
        services.AddSingleton<InteractionCapture>();
        services.AddSingleton<OwnerCaptureMiddleware>();

        // Register agent builder and sessions adapter for AG-UI and A2A.
        var assistantAgentBuilder = services.AddAIAgent(AgentKeys.Assistant, static (serviceProvider, key) =>
        {
            var agent = serviceProvider.GetRequiredService<IAIAgentFactory>().CreateAsync(key, serviceProvider).GetAwaiter().GetResult();
            var capture = serviceProvider.GetRequiredService<OwnerCaptureMiddleware>();
            return agent.AsBuilder().Use(runFunc: capture.RunAsync, runStreamingFunc: capture.RunStreamingAsync).Build(serviceProvider);
        });
        assistantAgentBuilder.WithSessionStore(static (_, _) => new FoundryConversationSessionAdapter(), ServiceLifetime.Singleton, withIsolation: false);

        // Register the restricted federation agent used by external callers on the separate federation endpoint.
        var federationAgentBuilder = services.AddAIAgent(AgentKeys.Federation, static (serviceProvider, key) =>
            serviceProvider.GetRequiredService<IAIAgentFactory>().CreateAsync(key, serviceProvider).GetAwaiter().GetResult());
        federationAgentBuilder.WithSessionStore(static (_, _) => new FoundryConversationSessionAdapter(), ServiceLifetime.Singleton, withIsolation: false);

        // Add AG-UI server.
        services.AddAGUIServer();

        // Add A2A servers for the assistant agent and the restricted federation agent.
        assistantAgentBuilder.AddA2AServer();
        federationAgentBuilder.AddA2AServer();

        // Anonymous installations do not even advertise tell_agent.
        var mcp = services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools([McpToolFactory.CreateAskAgent()]);

        if (authenticationOptions.Mode == AuthenticationMode.ApiKey)
        {
            mcp.WithTools([McpToolFactory.CreateTellAgent()]);
        }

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
