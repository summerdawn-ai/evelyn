using A2A;

using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api;
using Summerdawn.Evelyn.Api.Federation;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Orchestration;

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

// Federation requests are authenticated at the HTTP layer, and the federated query agent reads the resolved
// identity from the request context instead of from prompt text.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IFederationContext, HttpFederationContext>();

// Register agent builder and sessions adapter for AG-UI and A2A.
var queryAgentBuilder = builder.Services.AddAIAgent(AgentKeys.Query, static (services, key) =>
    services.GetRequiredService<IAIAgentFactory>().CreateAsync(key, services).GetAwaiter().GetResult());
queryAgentBuilder.WithSessionStore(
    static (_, _) => new FoundryConversationSessionAdapter(),
    ServiceLifetime.Singleton,
    withIsolation: false);

// Register the restricted federated query agent used by external callers on the separate federation endpoint.
var federatedQueryAgentBuilder = builder.Services.AddAIAgent(AgentKeys.FederatedQuery, static (services, key) =>
    services.GetRequiredService<IAIAgentFactory>().CreateAsync(key, services).GetAwaiter().GetResult());
federatedQueryAgentBuilder.WithSessionStore(
    static (_, _) => new FoundryConversationSessionAdapter(),
    ServiceLifetime.Singleton,
    withIsolation: false);

// Add AG-UI server.
builder.Services.AddAGUIServer();

// Add A2A servers for the internal agent and the restricted federated query agent.
queryAgentBuilder.AddA2AServer();
federatedQueryAgentBuilder.AddA2AServer();

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var app = builder.Build();

app.UseCors();

// External federation callers authenticate with their own federation API key against the application database.
app.UseWhen(
    static context => context.Request.Path.StartsWithSegments(FederationApiKeyMiddleware.FederationPathPrefix),
    static branch => branch.UseMiddleware<FederationApiKeyMiddleware>());

// If an API key is configured, require it on all other requests via the X-Api-Key header.
string? apiKey = app.Configuration["ApiKey"];
if (!string.IsNullOrWhiteSpace(apiKey))
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments(FederationApiKeyMiddleware.FederationPathPrefix))
        {
            await next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue("X-Api-Key", out var key) || key != apiKey)
        {
            context.Response.StatusCode = 403;
            return;
        }

        await next(context);
    });
}

app.MapGet("/check", () => Results.Ok());

var federationAdministration = app.MapGroup("/api/federation");
federationAdministration.MapGet("/grants", async (FederationService federationService, CancellationToken cancellationToken) =>
    Results.Ok(await federationService.ListGrantsAsync(cancellationToken)));
federationAdministration.MapPost("/grants", async (CreateFederationGrantRequest request, FederationService federationService, CancellationToken cancellationToken) =>
{
    try
    {
        var grant = await federationService.CreateGrantAsync(request, cancellationToken);
        return Results.Created($"/api/federation/grants/{grant.Id}", grant);
    }
    catch (FederationNameConflictException exception)
    {
        return Results.Conflict(exception.Message);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(exception.Message);
    }
});
federationAdministration.MapGet("/grants/{id}", async (string id, FederationService federationService, CancellationToken cancellationToken) =>
{
    var grant = await federationService.GetGrantAsync(id, cancellationToken);
    return grant is null ? Results.NotFound() : Results.Ok(grant);
});
federationAdministration.MapPut("/grants/{id}", async (string id, UpdateFederationGrantRequest request, FederationService federationService,
    CancellationToken cancellationToken) =>
{
    try
    {
        var grant = await federationService.UpdateGrantAsync(id, request, cancellationToken);
        return grant is null
            ? Results.NotFound()
            : Results.Ok(new FederationGrantSummary(grant.Id, grant.Name, grant.PolicyText, grant.CreatedUtc, grant.LastUpdatedUtc));
    }
    catch (FederationNameConflictException exception)
    {
        return Results.Conflict(exception.Message);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(exception.Message);
    }
});
federationAdministration.MapDelete("/grants/{id}", async (string id, FederationService federationService, CancellationToken cancellationToken) =>
    await federationService.DeleteGrantAsync(id, cancellationToken) ? Results.NoContent() : Results.NotFound());

federationAdministration.MapGet("/peers", async (FederationService federationService, CancellationToken cancellationToken) =>
    Results.Ok(await federationService.ListPeersAsync(cancellationToken)));
federationAdministration.MapGet("/peers/{id}", async (string id, FederationService federationService, CancellationToken cancellationToken) =>
{
    var peer = await federationService.GetPeerAsync(id, cancellationToken);
    return peer is null ? Results.NotFound() : Results.Ok(peer);
});
federationAdministration.MapPost("/peers", async (CreateFederationPeerRequest request, FederationService federationService, CancellationToken cancellationToken) =>
{
    try
    {
        var peer = await federationService.CreatePeerAsync(request, cancellationToken);
        return Results.Created($"/api/federation/peers/{peer.Id}", peer);
    }
    catch (FederationNameConflictException exception)
    {
        return Results.Conflict(exception.Message);
    }
    catch (FederationPeerValidationException exception)
    {
        return Results.BadRequest(exception.Message);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(exception.Message);
    }
});
federationAdministration.MapPut("/peers/{id}", async (string id, UpdateFederationPeerRequest request, FederationService federationService,
    CancellationToken cancellationToken) =>
{
    try
    {
        var peer = await federationService.UpdatePeerAsync(id, request, cancellationToken);
        return peer is null ? Results.NotFound() : Results.Ok(peer);
    }
    catch (FederationNameConflictException exception)
    {
        return Results.Conflict(exception.Message);
    }
    catch (FederationPeerValidationException exception)
    {
        return Results.BadRequest(exception.Message);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(exception.Message);
    }
});
federationAdministration.MapDelete("/peers/{id}", async (string id, FederationService federationService, CancellationToken cancellationToken) =>
    await federationService.DeletePeerAsync(id, cancellationToken) ? Results.NoContent() : Results.NotFound());

app.MapPost("/api/query", async (QueryRequest request, QueryService queryService, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["question"] = ["Question is required."],
        });
    }

    var result = await queryService.AskAsync(request.Question, request.ConversationId, cancellationToken);
    return Results.Ok(new QueryResponse(result.Answer, result.ConversationId, result.Usage));
});

// Add AG-UI endpoint.
// The AG-UI stream currently includes rawEvent payloads; we are waiting for https://github.com/ag-ui-protocol/ag-ui/issues/2297 before disabling them here.
var aguiEndpoints = app.MapGroup("");
aguiEndpoints.AddEndpointFilter<FoundryConversationThreadIdEndpointFilter>();
aguiEndpoints.MapAGUIServer(AgentKeys.Query, "/api/agent");

// Add A2A endpoints. The decorator injects the provider-owned conversation ID before the native server resolves a session.
var a2aRequestHandler = new FoundryConversationA2ARequestHandler(
    app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.Query),
    app.Services.GetRequiredService<ChatClientFactory>());
var a2aAgentCard = new AgentCard();
A2A.AspNetCore.A2ARouteBuilderExtensions.MapHttpA2A(app, a2aRequestHandler, a2aAgentCard, "/api/a2a");
A2A.AspNetCore.A2ARouteBuilderExtensions.MapA2A(app, a2aRequestHandler, "/api/a2a/rpc");

// Add the separate external federation A2A endpoints, backed by the restricted federated query agent.
app.MapGet($"{FederationApiKeyMiddleware.FederationPathPrefix}/policy", async (IFederationGrantProvider federationGrantProvider, CancellationToken cancellationToken) =>
{
    var grant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken);
    return grant is null ? Results.Unauthorized() : Results.Ok(new FederationPolicyResponse(grant.Name, grant.PolicyText));
});

var federatedQueryRequestHandler = new FoundryConversationA2ARequestHandler(
    app.Services.GetRequiredKeyedService<A2AServer>(AgentKeys.FederatedQuery),
    app.Services.GetRequiredService<ChatClientFactory>());
var federatedQueryAgentCard = new AgentCard();
A2A.AspNetCore.A2ARouteBuilderExtensions.MapHttpA2A(app, federatedQueryRequestHandler, federatedQueryAgentCard, FederationApiKeyMiddleware.FederationPathPrefix);
A2A.AspNetCore.A2ARouteBuilderExtensions.MapA2A(app, federatedQueryRequestHandler, $"{FederationApiKeyMiddleware.FederationPathPrefix}/rpc");

await app.RunAsync();
