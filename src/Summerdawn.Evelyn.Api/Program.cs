using Summerdawn.Evelyn.Services;
using Summerdawn.Evelyn.Services.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

string localSettingsPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Summerdawn.ai", "Evelyn", "appsettings.json");

if (File.Exists(localSettingsPath))
{
    builder.Configuration.AddJsonFile(localSettingsPath, optional: false, reloadOnChange: false);
}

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
    options.LogToStandardErrorThreshold = Microsoft.Extensions.Logging.LogLevel.Trace;
});

var app = builder.Build();

app.UseCors();

app.MapPost("/api/query", async (
    QueryRequest request,
    QueryService queryService,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["question"] = ["Question is required."],
        });
    }

    string answer = await queryService.AskAsync(request.Question, cancellationToken: cancellationToken);
    return Results.Ok(new QueryResponse(answer));
});

await app.RunAsync();

internal sealed record QueryRequest(string Question);

internal sealed record QueryResponse(string Answer);
