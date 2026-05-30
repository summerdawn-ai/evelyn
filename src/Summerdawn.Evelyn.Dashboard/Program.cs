using Summerdawn.Evelyn.Services.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

// Enable static web assets (Blazor framework JS, scoped CSS, etc.) regardless of environment.
// In Development this is already enabled by default. In Production this allows running from
// source (dotnet run) as well as from published output — UseStaticWebAssets is a no-op when
// the manifest is absent, so published deployments (where files are physically in wwwroot) are unaffected.
builder.WebHost.UseStaticWebAssets();

// Load shared settings from the well-known local data directory (same location used by the DevHarness).
string localSettingsPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Summerdawn.ai", "Evelyn", "appsettings.json");

if (File.Exists(localSettingsPath))
{
    builder.Configuration.AddJsonFile(localSettingsPath, optional: false, reloadOnChange: false);
}

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddEvelynServices(builder.Configuration);

// All log output to stderr so stdout is clean.
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = Microsoft.Extensions.Logging.LogLevel.Trace;
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<Summerdawn.Evelyn.Dashboard.Components.App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
