using System.Security.Cryptography;
using System.Text;

using Microsoft.Net.Http.Headers;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Serves the embedded client and its content-addressed assets.
/// </summary>
internal static class DashboardEndpoints
{
    /// <summary>
    /// Maps the dashboard shell and gives each script and stylesheet a URL unique to its contents.
    /// </summary>
    internal static void MapDashboard(this WebApplication app)
    {
        string html = Encoding.UTF8.GetString(ReadResource("index.html"));
        foreach (string file in new[] { "dashboard.js", "dashboard.css" })
        {
            byte[] content = ReadResource(file);
            string path = $"/assets/{Convert.ToHexString(SHA256.HashData(content))}/{file}";
            string mediaType = file.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "text/css";
            html = html.Replace($"/{file}", path, StringComparison.Ordinal);

            app.MapMethods(path, [HttpMethods.Get, HttpMethods.Head], (HttpResponse response) =>
            {
                response.Headers.CacheControl = "public,max-age=31536000,immutable";
                return Results.Bytes(content, mediaType);
            }).ShortCircuit();
        }

        // Revalidate the shell on every navigation so a normal reload discovers changed asset URLs.
        byte[] shell = Encoding.UTF8.GetBytes(html);
        var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(shell))}\"");
        IResult Index(HttpResponse response)
        {
            response.Headers.CacheControl = "no-cache";
            return Results.Bytes(shell, "text/html; charset=utf-8", entityTag: tag);
        }

        app.MapMethods("/index.html", [HttpMethods.Get, HttpMethods.Head], Index);
        app.MapMethods("/{*path:nonfile}", [HttpMethods.Get, HttpMethods.Head], Index).WithOrder(int.MaxValue);
    }

    private static byte[] ReadResource(string file)
    {
        using var stream = typeof(DashboardEndpoints).Assembly.GetManifestResourceStream(file)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
