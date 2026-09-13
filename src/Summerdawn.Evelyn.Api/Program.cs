using A2A;
using A2A.AspNetCore;

using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;
using Microsoft.AspNetCore.Authorization;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api;
using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile(Path.Combine(EvelynOptions.DefaultDataDirectory, "appsettings.json"), optional: true, position: 0);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddEvelynServices(builder.Configuration);
builder.Services.AddControllers();

string? userApiKey = builder.Configuration["ApiKey"];

// Register API-key authentication for the configured default and federation callers.
builder.Services.AddAuthentication()
    .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
        EvelynAuthenticationSchemes.ApiKey,
        options => options.ApiKey = userApiKey)
    .AddScheme<ApiKeyAuthenticationOptions, FederationApiKeyAuthenticationHandler>(EvelynAuthenticationSchemes.FederationApiKey, _ => { });

// Register the default policy only when a user API key is configured, so an unconfigured API permits anonymous access.
var defaultPolicyBuilder = new AuthorizationPolicyBuilder();
if (!string.IsNullOrWhiteSpace(userApiKey))
{
    defaultPolicyBuilder
        .AddAuthenticationSchemes(EvelynAuthenticationSchemes.ApiKey)
        .RequireAuthenticatedUser();
}

// Register the federation policy with its database-backed API-key scheme.
var federationPolicyBuilder = new AuthorizationPolicyBuilder(EvelynAuthenticationSchemes.FederationApiKey)
    .RequireAuthenticatedUser();

var authorizationBuilder = builder.Services.AddAuthorizationBuilder();
if (!string.IsNullOrWhiteSpace(userApiKey))
{
    authorizationBuilder.AddPolicy(EvelynAuthorizationPolicies.Default, defaultPolicyBuilder.Build());
}

authorizationBuilder.AddPolicy(EvelynAuthorizationPolicies.Federation, federationPolicyBuilder.Build());

// Federation requests are authenticated at the HTTP layer, and the federation agent reads the resolved
// identity from the request context instead of from prompt text.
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

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/check", () => Results.Ok());
var controllerEndpoints = app.MapControllers();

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
    !string.IsNullOrWhiteSpace(userApiKey));
var a2aHttpEndpoint = app.MapHttpA2A(a2aRequestHandler, a2aAgentCard, "/api/a2a");
var a2aRpcEndpoint = app.MapA2A(a2aRequestHandler, "/api/a2a/rpc");

// Keep the default API auth-less until a user key is configured; only then apply the default policy.
if (!string.IsNullOrWhiteSpace(userApiKey))
{
    controllerEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    aguiEndpoints.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    a2aHttpEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
    a2aRpcEndpoint.RequireAuthorization(EvelynAuthorizationPolicies.Default);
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
    .RequireAuthorization(EvelynAuthorizationPolicies.Federation);
app.MapA2A(federationRequestHandler, $"{federationA2APath}/rpc")
    .RequireAuthorization(EvelynAuthorizationPolicies.Federation);

app.MapGet($"{federationA2APath}/policy", async (IFederationGrantProvider federationGrantProvider, CancellationToken cancellationToken) =>
{
    var grant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken);
    return grant is null ? Results.Unauthorized() : Results.Ok(new FederationPolicyResponse(grant.Name, grant.PolicyText));
}).RequireAuthorization(EvelynAuthorizationPolicies.Federation);

await app.RunAsync();
