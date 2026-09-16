using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Api.DependencyInjection;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides configuration reporting extensions for a running Server host.
/// </summary>
internal static class ConfigurationReporter
{
    /// <summary>
    /// Logs the selected host URL and the discovered API routes.
    /// </summary>
    /// <param name="app">The started web application.</param>
    /// <param name="features">The web surfaces hosted by the application.</param>
    internal static void LogEndpointUrls(this WebApplication app, ServerFeatures features)
    {
        string baseUrl = app.Urls.FirstOrDefault()
            ?? throw new InvalidOperationException("The Server host did not expose a listening URL after startup.");
        var mappings = app.GetEvelynApiMappings();

        var logger = app.Services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(ConfigurationReporter).FullName!);

        logger.LogInformation("Evelyn is listening on {BaseUrl}.", baseUrl);

        if (features.HasFlag(ServerFeatures.Dashboard))
        {
            logger.LogInformation("Evelyn dashboard is available at {Endpoint}.", new Uri($"{baseUrl.TrimEnd('/')}/"));
        }

        if (features.HasFlag(ServerFeatures.Api))
        {
            foreach (var mapping in mappings)
            {
                var endpoint = new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), mapping.Value.TrimStart('/'));
                logger.LogInformation("Evelyn {Surface} endpoint is available at {Endpoint}.", mapping.Key, endpoint);
            }
        }
    }

    /// <summary>
    /// Logs the configured API authentication settings.
    /// </summary>
    /// <param name="app">The started web application.</param>
    internal static void LogAuthentication(this WebApplication app)
    {
        var authenticationMode = Enum.TryParse(
            app.Configuration["Authentication:Mode"],
            ignoreCase: true,
            out AuthenticationMode configuredMode)
            ? configuredMode
            : AuthenticationMode.None;

        var logger = app.Services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(ConfigurationReporter).FullName!);
        logger.LogInformation("Evelyn API authentication mode is {AuthenticationMode}.", authenticationMode);
        if (authenticationMode == AuthenticationMode.None)
        {
            logger.LogWarning("Evelyn API authentication is disabled; the API accepts anonymous normal-surface requests.");
        }
    }
}
