using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.Net.Http.Headers;

namespace Summerdawn.Evelyn.Dashboard.DependencyInjection;

/// <summary>
/// Maps the embedded dashboard for standalone and combined hosting.
/// </summary>
public static class WebApplicationExtensions
{
    /// <summary>
    /// Serves the browser's API configuration, versioned JavaScript and CSS, and the HTML entry point for dashboard routes.
    /// </summary>
    /// <param name="app">The application that serves the dashboard.</param>
    /// <param name="apiBaseUrl">The separately hosted API address. Omit it to use the browser's origin, including behind a reverse proxy.</param>
    /// <returns>The same application so the host can map additional endpoints.</returns>
    public static WebApplication MapEvelynDashboard(this WebApplication app, string? apiBaseUrl = null)
    {
        // Expose only the public API address. Both settings URLs must reflect the current host even after a restart.
        byte[] settings = JsonSerializer.SerializeToUtf8Bytes(new { Api = new { BaseUrl = apiBaseUrl ?? string.Empty } });
        IResult Configuration(HttpResponse response)
        {
            response.Headers.CacheControl = "no-store";
            return Results.Bytes(settings, "application/json");
        }

        app.MapMethods("/appsettings.json", [HttpMethods.Get, HttpMethods.Head], Configuration);
        app.MapMethods($"/appsettings.{app.Environment.EnvironmentName}.json", [HttpMethods.Get, HttpMethods.Head], Configuration);

        // Resolve both URLs at startup. An update changes only the URLs of bundles whose contents changed.
        string html = Encoding.UTF8.GetString(ReadResource("index.html"));
        foreach (string file in new[] { "dashboard.js", "dashboard.css" })
        {
            byte[] content = ReadResource(file);
            string path = $"/assets/{Convert.ToHexString(SHA256.HashData(content))}/{file}";
            string mediaType = file.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "text/css";
            html = html.Replace($"/{file}", path, StringComparison.Ordinal);

            // These public assets never change at a given URL. Serve them directly without running the API middleware.
            app.MapMethods(path, [HttpMethods.Get, HttpMethods.Head], (HttpResponse response) =>
            {
                response.Headers.CacheControl = "public,max-age=31536000,immutable";
                return Results.Bytes(content, mediaType);
            }).ShortCircuit();
        }

        // Revalidate the HTML on every navigation. Its ETag covers the rewritten URLs so a reload picks up new bundles.
        byte[] shell = Encoding.UTF8.GetBytes(html);
        var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(shell))}\"");
        IResult Index(HttpResponse response)
        {
            response.Headers.CacheControl = "no-cache";
            return Results.Bytes(shell, "text/html; charset=utf-8", entityTag: tag);
        }

        // The browser handles deep links such as /settings/peers/new. Give API routes priority and let missing files return 404.
        app.MapMethods("/index.html", [HttpMethods.Get, HttpMethods.Head], Index);
        app.MapMethods("/{*path:nonfile}", [HttpMethods.Get, HttpMethods.Head], Index).WithOrder(int.MaxValue);
        return app;
    }

    private static byte[] ReadResource(string file)
    {
        using var stream = typeof(WebApplicationExtensions).Assembly.GetManifestResourceStream(file)
            ?? throw new InvalidOperationException($"Missing embedded dashboard resource '{file}'.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
