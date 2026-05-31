using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

using Summerdawn.Evelyn.Dashboard.Components;
using Summerdawn.Evelyn.Dashboard.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

string? configuredApiBaseUrl = builder.Configuration["Api:BaseUrl"];
var apiBaseAddress = string.IsNullOrWhiteSpace(configuredApiBaseUrl)
    ? new Uri(builder.HostEnvironment.BaseAddress)
    : Uri.TryCreate(configuredApiBaseUrl, UriKind.Absolute, out var absoluteApiBaseAddress)
        ? absoluteApiBaseAddress
        : new Uri(new Uri(builder.HostEnvironment.BaseAddress), configuredApiBaseUrl);

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = apiBaseAddress });
builder.Services.AddScoped<EvelynApiClient>();

await builder.Build().RunAsync();
