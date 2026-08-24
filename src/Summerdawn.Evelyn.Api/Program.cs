using A2A;

using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Hosting.AGUI.AspNetCore;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Api;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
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

// Register agent builder and sessions adapter for AG-UI and A2A.
var queryAgentBuilder = builder.Services.AddAIAgent(AgentKeys.Query, static (services, key) =>
    services.GetRequiredService<IAIAgentFactory>().CreateAsync(key, services).GetAwaiter().GetResult());
queryAgentBuilder.WithSessionStore(
    static (_, _) => new FoundryConversationSessionAdapter(),
    ServiceLifetime.Singleton,
    withIsolation: false);

// Add AG-UI server.
builder.Services.AddAGUIServer();

// Add A2A server.
queryAgentBuilder.AddA2AServer();

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var app = builder.Build();

app.UseCors();

// If an API key is configured, require it on all requests via the X-Api-Key header.
string? apiKey = app.Configuration["ApiKey"];
if (!string.IsNullOrWhiteSpace(apiKey))
{
    app.Use(async (context, next) =>
    {
        if (!context.Request.Headers.TryGetValue("X-Api-Key", out var key) || key != apiKey)
        {
            context.Response.StatusCode = 403;
            return;
        }

        await next(context);
    });
}

app.MapGet("/check", () => Results.Ok());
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

await app.RunAsync();
