using Summerdawn.Evelyn.Api;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;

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
app.MapPost("/api/query", QueryEndpointHandlers.HandleQueryAsync);
app.MapPost("/api/query/stream", QueryEndpointHandlers.HandleQueryStream);

await app.RunAsync();
