using System.Diagnostics;
using System.Security.Cryptography;

using Microsoft.AspNetCore.WebUtilities;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Opens the browser and receives the authorization code for an interactive LinkedIn login.
/// </summary>
internal static class LinkedInAuthenticationReceiver
{
    private const int Port = 52381;
    private const string CallbackPath = "/linkedin/callback";

    /// <summary>
    /// Opens LinkedIn in the system browser and returns the authorization code for the session to exchange.
    /// </summary>
    /// <remarks>
    /// Starts the HTTPS loopback listener before opening the browser. Each attempt has a fresh state value
    /// and a five-minute timeout. The listener stops when the attempt ends.
    /// </remarks>
    internal static async Task<string> AuthorizeAsync(string scope, CancellationToken cancellationToken)
    {
        string state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string url = QueryHelpers.AddQueryString("https://www.linkedin.com/oauth/v2/authorization", new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = "78kuwuh10vxdvo",
            ["redirect_uri"] = $"https://localhost:{Port}{CallbackPath}",
            ["scope"] = scope,
            ["state"] = state,
        });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Keep the callback independent of server endpoints and keep authorization codes out of request logs.
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(options => options.ListenLocalhost(Port, listen => listen.UseHttps()));
        await using var app = builder.Build();
        app.Run(context => HandleCallbackAsync(context, state, result));

        await app.StartAsync(timeout.Token);
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return await result.Task.WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("LinkedIn login timed out. Run 'evelyn login connector LinkedIn' again.");
        }
        finally
        {
            await app.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Ignores unsolicited callbacks and consumes the first matching response, including a denial.
    /// </summary>
    internal static async Task HandleCallbackAsync(HttpContext context, string state, TaskCompletionSource<string> result)
    {
        var request = context.Request;
        var query = request.Query;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!HttpMethods.IsGet(request.Method) || request.Host != new HostString("localhost", Port) || request.Path != CallbackPath
            || query["state"].Count != 1 || query["state"][0] != state)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var code = query["code"];
        bool success = !query.ContainsKey("error") && code.Count == 1 && !string.IsNullOrWhiteSpace(code[0]);
        bool accepted = success ? result.TrySetResult(code[0]!)
            : result.TrySetException(new InvalidOperationException("LinkedIn authorization was canceled or did not return a valid code."));
        if (!accepted)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        await context.Response.WriteAsync(success ? "Return to Evelyn to see the login result. You can close this tab."
            : "LinkedIn authorization failed. You can close this tab.");
    }
}
