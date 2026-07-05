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
    return Results.Ok(new QueryResponse(result.Answer, result.ConversationId));
});

await app.RunAsync();
