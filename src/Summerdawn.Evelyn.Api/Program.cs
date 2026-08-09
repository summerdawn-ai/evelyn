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

await app.RunAsync();
