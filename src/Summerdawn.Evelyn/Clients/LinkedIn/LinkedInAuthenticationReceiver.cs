using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Opens the browser and receives the authorization code for an interactive LinkedIn login.
/// </summary>
internal static class LinkedInAuthenticationReceiver
{
    private const string Authority = "localhost:8784";
    private const string CallbackPath = "/auth/callback";
    private const string Redirect = $"http://{Authority}{CallbackPath}";

    /// <summary>
    /// Opens LinkedIn in the system browser and returns the authorization code for the session to exchange.
    /// </summary>
    public static Task<string> AuthorizeAsync(string scope, CancellationToken cancellationToken) =>
        AuthorizeAsync(scope, OpenBrowser, cancellationToken);

    internal static async Task<string> AuthorizeAsync(string scope, Action<string> openBrowser, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var query = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = "78kuwuh10vxdvo",
            ["redirect_uri"] = Redirect,
            ["scope"] = scope,
            ["state"] = state,
        });
        string url = $"https://www.linkedin.com/oauth/v2/authorization?{await query.ReadAsStringAsync(cancellationToken)}";

        // Closing the browser tab must not change the outcome of an accepted callback.
        using var listener = new HttpListener { IgnoreWriteExceptions = true };
        // HttpListener requires a trailing slash. Check the exact callback path on each request.
        listener.Prefixes.Add($"http://{Authority}/auth/");
        listener.Start();
        openBrowser(url);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            return await WaitForCallbackAsync(listener, state, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("LinkedIn login timed out. Run 'evelyn login connector LinkedIn' again.");
        }
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // Browser launch exceptions can include the authorization URL and state.
            throw new InvalidOperationException("Could not open the default browser for LinkedIn login.");
        }
    }

    /// <summary>
    /// Ignores unsolicited callbacks and consumes the first matching response, including a denial.
    /// </summary>
    private static async Task<string> WaitForCallbackAsync(HttpListener listener, string state, CancellationToken cancellationToken)
    {
        while (true)
        {
            var context = await listener.GetContextAsync().WaitAsync(cancellationToken);
            var request = context.Request;
            using var response = context.Response;
            var query = request.QueryString;
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";

            if (!request.IsLocal || request.HttpMethod != "GET" || request.Headers["Host"] != Authority || request.Url?.AbsolutePath != CallbackPath
                || query.GetValues("state") is not [var receivedState] || receivedState != state)
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                continue;
            }

            if (query.GetValues("error") is not null || query.GetValues("code") is not [var code] || string.IsNullOrWhiteSpace(code))
            {
                response.Close("LinkedIn authorization failed. You can close this tab."u8.ToArray(), true);
                throw new InvalidOperationException("LinkedIn authorization was canceled or did not return a valid code.");
            }

            response.Close("Return to Evelyn to see the login result. You can close this tab."u8.ToArray(), true);
            return code;
        }
    }
}
