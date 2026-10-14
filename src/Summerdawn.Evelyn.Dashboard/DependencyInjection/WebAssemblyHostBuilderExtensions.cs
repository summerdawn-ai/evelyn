using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

using Summerdawn.Evelyn.Dashboard.Components;
using Summerdawn.Evelyn.Dashboard.Services;

namespace Summerdawn.Evelyn.Dashboard.DependencyInjection;

/// <summary>
/// Configures the client-side host for the Evelyn dashboard.
/// </summary>
internal static class WebAssemblyHostBuilderExtensions
{
    /// <summary>
    /// Adds the dashboard root components and API client services.
    /// </summary>
    /// <param name="builder">The WebAssembly host builder to configure.</param>
    /// <returns>The same builder so additional client services can be chained.</returns>
    public static WebAssemblyHostBuilder AddEvelynDashboard(this WebAssemblyHostBuilder builder)
    {
        builder.RootComponents.Add<App>("#app");
        builder.RootComponents.Add<HeadOutlet>("head::after");

        var hostBaseAddress = new Uri(builder.HostEnvironment.BaseAddress);
        string? configuredApiBaseUrl = builder.Configuration["Api:BaseUrl"];
        var apiBaseAddress = ResolveApiBaseAddress(hostBaseAddress, configuredApiBaseUrl);

        builder.Services.AddScoped(_ => new HttpClient { BaseAddress = apiBaseAddress });
        builder.Services.AddScoped<EvelynApiClient>();
        return builder;
    }

    private static Uri ResolveApiBaseAddress(Uri hostBaseAddress, string? configuredApiBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(configuredApiBaseUrl))
        {
            return hostBaseAddress;
        }

        if (Uri.TryCreate(configuredApiBaseUrl, UriKind.Absolute, out var absoluteApiBaseAddress))
        {
            // A development-only loopback target must not escape into a dashboard served through a public tunnel.
            return absoluteApiBaseAddress.IsLoopback && !hostBaseAddress.IsLoopback ? hostBaseAddress : absoluteApiBaseAddress;
        }

        return new Uri(hostBaseAddress, configuredApiBaseUrl);
    }
}
