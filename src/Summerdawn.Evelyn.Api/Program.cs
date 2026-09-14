using System.Security.Claims;
using System.Threading.RateLimiting;

using A2A;
using A2A.AspNetCore;

using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;
using Microsoft.AspNetCore.Authorization;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api;
using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Api.Protocols;
using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile(Path.Combine(EvelynOptions.DefaultDataDirectory, "appsettings.json"), optional: true, position: 0);

// Load authentication settings from configuration.
var authenticationOptions = builder.Configuration.GetSection("Authentication").Get<AuthenticationOptions>() ?? new AuthenticationOptions();
if (authenticationOptions.Mode == AuthenticationMode.ApiKey && string.IsNullOrWhiteSpace(authenticationOptions.ApiKey))
{
    throw new InvalidOperationException("Authentication:ApiKey must be configured when Authentication:Mode is ApiKey.");
}

// Register core Evelyn services.
builder.Services.AddEvelynServices(builder.Configuration);

// Register REST API controllers.
builder.Services.AddControllers();

// Register CORS.
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// Register API-key authentication, with separate policies for user vs. federation callers.
builder.Services.AddAuthentication()
    .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
        EvelynAuthenticationSchemes.ApiKey,
        options => options.ApiKey = authenticationOptions.ApiKey)
    .AddScheme<ApiKeyAuthenticationOptions, FederationApiKeyAuthenticationHandler>(EvelynAuthenticationSchemes.FederationApiKey, _ => { });

// Register a rate limiter for federation callers with per-grant quotas to control agent cost.
const string federationRateLimitPolicy = "FederationRateLimit";
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(federationRateLimitPolicy, context =>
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
                    AutoReplenishment = true
                }),
                new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = 100,
                    Window = TimeSpan.FromHours(1),
                    SegmentsPerWindow = 60,
                    QueueLimit = 0,
                    AutoReplenishment = true
                })));
    });
});

// Register authorization policies for user and federation callers, but
// permit anonymous user access when normal API authentication is disabled.
bool userAuthenticationEnabled = authenticationOptions.Mode == AuthenticationMode.ApiKey;
var defaultPolicyBuilder = new AuthorizationPolicyBuilder();
if (userAuthenticationEnabled)
{
    defaultPolicyBuilder
        .AddAuthenticationSchemes(EvelynAuthenticationSchemes.ApiKey)
        .RequireAuthenticatedUser();
}

var federationPolicyBuilder = new AuthorizationPolicyBuilder(EvelynAuthenticationSchemes.FederationApiKey)
    .RequireAuthenticatedUser();

var authorizationBuilder = builder.Services.AddAuthorizationBuilder();
if (userAuthenticationEnabled)
{
    authorizationBuilder.AddPolicy(EvelynAuthorizationPolicies.Default, defaultPolicyBuilder.Build());
}

authorizationBuilder.AddPolicy(EvelynAuthorizationPolicies.Federation, federationPolicyBuilder.Build());

// Register federation context accessor from HTTP context.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IFederationContextAccessor, HttpFederationContextAccessor>();

// Register agent builder and sessions adapter for AG-UI and A2A.
var assistantAgentBuilder = builder.Services.AddAIAgent(AgentKeys.Assistant, static (services, key) =>
    services.GetRequiredService<IAIAgentFactory>().CreateAsync(key, services).GetAwaiter().GetResult());
assistantAgentBuilder.WithSessionStore(
    static (_, _) => new FoundryConversationSessionAdapter(),
    ServiceLifetime.Singleton,
    withIsolation: false);

// Register the restricted federation agent used by external callers on the separate federation endpoint.
var federationAgentBuilder = builder.Services.AddAIAgent(AgentKeys.Federation, static (services, key) =>
    services.GetRequiredService<IAIAgentFactory>().CreateAsync(key, services).GetAwaiter().GetResult());
federationAgentBuilder.WithSessionStore(
    static (_, _) => new FoundryConversationSessionAdapter(),
    ServiceLifetime.Singleton,
    withIsolation: false);

// Add AG-UI server.
builder.Services.AddAGUIServer();

// Add A2A servers for the assistant agent and the restricted federation agent.
assistantAgentBuilder.AddA2AServer();
federationAgentBuilder.AddA2AServer();

// Add an MCP server exposing the assistant agent as a single natural-language tool.
builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools([McpToolFactory.CreateAskAgent()]);

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var app = builder.Build();

app.UseCors();

// Enable authentication, authorization, and rate limiting.
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Add REST endpoints.
var controllerEndpoints = app.MapControllers();

// Add authenticated check endpoint so the dashboard can verify connectivity.
var checkEndpoint = app.MapGet("/check", () => Results.Ok());

// Add AG-UI endpoint.
// The AG-UI stream currently includes rawEvent payloads; we are waiting for https://github.com/ag-ui-protocol/ag-ui/issues/2297 before disabling them here.
var aguiEndpoints = app.MapGroup("");
aguiEndpoints.AddEndpointFilter<FoundryConversationThreadIdEndpointFilter>();
aguiEndpoints.MapAGUIServer(AgentKeys.Assistant, "/api/agent");

// Add A2A endpoints. The decorator injects the provider-owned conversation ID before the native server resolves a session.
var a2aRequestHandler = new FoundryConversationA2ARequestHandler(
    app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.Assistant),
    app.Services.GetRequiredService<ChatClientFactory>());
var a2aAgentCard = A2AAgentCardFactory.Create(
    "Evelyn",
    "Evelyn's general-purpose assistant for questions over configured data and tools.",
    "/api/a2a",
    "/api/a2a/rpc",
    EvelynAuthenticationSchemes.ApiKey,
    userAuthenticationEnabled);
var a2aHttpEndpoint = app.MapHttpA2A(a2aRequestHandler, a2aAgentCard, "/api/a2a");
var a2aRpcEndpoint = app.MapA2A(a2aRequestHandler, "/api/a2a/rpc");

// Add the stateless MCP endpoint for consumer agent clients.
var mcpEndpoint = app.MapMcp("/api/mcp");

// Keep the default API auth-less when normal API authentication is disabled.
if (userAuthenticationEnabled)
{
    controllerEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    checkEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    aguiEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    a2aHttpEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    a2aRpcEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    mcpEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
}

// Add the separate external federation A2A endpoints, backed by the restricted federation agent.
const string federationA2APath = "/api/a2a/federation";
var federationRequestHandler = new FoundryConversationA2ARequestHandler(
    app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.Federation),
    app.Services.GetRequiredService<ChatClientFactory>());
var federationAgentCard = A2AAgentCardFactory.Create(
    "Evelyn Federation",
    "Evelyn's restricted federation assistant for approved external callers.",
    federationA2APath,
    $"{federationA2APath}/rpc",
    EvelynAuthenticationSchemes.FederationApiKey,
    requiresAuthentication: true);
app.MapHttpA2A(federationRequestHandler, federationAgentCard, federationA2APath)
    .RequireAuthorization(EvelynAuthorizationPolicies.Federation)
    .RequireRateLimiting(federationRateLimitPolicy);
app.MapA2A(federationRequestHandler, $"{federationA2APath}/rpc")
    .RequireAuthorization(EvelynAuthorizationPolicies.Federation)
    .RequireRateLimiting(federationRateLimitPolicy);

app.MapGet($"{federationA2APath}/policy", async (IFederationGrantProvider federationGrantProvider, CancellationToken cancellationToken) =>
{
    var grant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken);
    return grant is null ? Results.Unauthorized() : Results.Ok(new FederationPolicyResponse(grant.Name, grant.PolicyText));
}).RequireAuthorization(EvelynAuthorizationPolicies.Federation);

await app.RunAsync();
