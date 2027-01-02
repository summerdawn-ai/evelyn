using Summerdawn.Evelyn.Dashboard.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

string? apiBaseUrl = builder.Configuration["Api:BaseUrl"];
if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var apiUri) || apiUri.Scheme is not ("http" or "https"))
{
    throw new InvalidOperationException("Set Api:BaseUrl to the absolute HTTP or HTTPS URL of the Evelyn API.");
}

var app = builder.Build();

app.MapEvelynDashboard(apiBaseUrl);

await app.RunAsync();
