using System.Buffers.Text;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Runs the browser authorization flow for Sign in with ChatGPT.
/// </summary>
internal static class ChatGptAuthenticationReceiver
{
    private const string Authority = "127.0.0.1:1455";
    private const string CallbackPath = "/auth/callback";
    private const string Redirect = $"http://{Authority}{CallbackPath}";

    /// <summary>
    /// Opens the authorization page, exchanges the callback code for tokens and verifies the account identity.
    /// </summary>
    /// <returns>The issued or reused client ID, the verified account subject and the token response.</returns>
    public static async Task<(string Client, string Subject, JsonElement Tokens)> AuthorizeAsync(HttpClient http, string hostId, string? client,
        string? idToken, CancellationToken cancellationToken)
    {
        var (code, callbackClient, verifier, nonce) = await ReceiveCodeAsync(hostId, client, idToken, OpenBrowser, cancellationToken);

        // A first callback must supply the issued ID. A returning callback can omit it but must never replace it.
        client ??= callbackClient;
        if (string.IsNullOrWhiteSpace(client) || client == "dynamic_agent_client" || (callbackClient ?? client) != client)
        {
            throw new InvalidOperationException("Missing or unexpected OAuth client ID.");
        }

        // Redeem the code with the issued client ID and the verifier that matches the browser's PKCE challenge.
        using var grant = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = client,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = Redirect,
            ["resource"] = ChatGptAuthenticationSession.Resource
        });
        using var exchange = await http.PostAsync($"{ChatGptAuthenticationSession.Issuer}/api/accounts/oauth/token", grant, cancellationToken);
        exchange.EnsureSuccessStatusCode();
        var tokens = await exchange.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // Only trust the subject after verifying the signature, issuer, audience, lifetime and this attempt's nonce.
        var keys = new JsonWebKeySet(await http.GetStringAsync($"{ChatGptAuthenticationSession.Issuer}/.well-known/jwks.json", cancellationToken));
        var identity = await new JsonWebTokenHandler().ValidateTokenAsync(tokens.GetProperty("id_token").GetString(), new TokenValidationParameters
        {
            ValidIssuer = ChatGptAuthenticationSession.Issuer,
            ValidAudience = client,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKeys = keys.GetSigningKeys(),
            ClockSkew = TimeSpan.Zero
        });
        if (!identity.IsValid || identity.ClaimsIdentity.FindFirst("nonce")?.Value != nonce
            || identity.ClaimsIdentity.FindFirst("sub")?.Value is not { Length: > 0 } subject)
        {
            throw new InvalidOperationException("Could not validate the ChatGPT identity token.");
        }

        return (client, subject, tokens);
    }

    /// <summary>
    /// Receives the authorization code and optional client ID together with the secrets for this attempt.
    /// </summary>
    internal static async Task<(string Code, string? Client, string Verifier, string Nonce)> ReceiveCodeAsync(string hostId, string? client, string? idToken,
        Action<string> openBrowser, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // State ties the callback to this browser attempt. The nonce ties the ID token to it.
        // Send only the PKCE challenge to the browser and keep its verifier for the code exchange.
        string state = RandomValue();
        string nonce = RandomValue();
        string verifier = RandomValue();
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = client ?? "dynamic_agent_client",
            ["ext_agent_host_id"] = hostId,
            ["response_type"] = "code",
            ["redirect_uri"] = Redirect,
            ["scope"] = $"openid profile email offline_access resource.invoke {ChatGptAuthenticationSession.PlanScope}",
            ["resource"] = ChatGptAuthenticationSession.Resource,
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
        };

        // Only the first authorization creates a named registration. Later sign-ins use the issued client ID.
        if (client is null)
        {
            parameters["agent_name_hint"] = "Evelyn";
        }
        else if (idToken is not null)
        {
            // Hint the current account only while signed in. Logout clears this hint but keeps the client ID.
            parameters["id_token_hint"] = idToken;
        }

        using var query = new FormUrlEncodedContent(parameters);
        string url = $"{ChatGptAuthenticationSession.Issuer}/api/accounts/authorize?{await query.ReadAsStringAsync(cancellationToken)}";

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
            var (code, callbackClient) = await WaitForCallbackAsync(listener, state, timeout.Token);
            return (code, callbackClient, verifier, nonce);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Sign in with ChatGPT timed out.");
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
            // Browser launch exceptions can include the full URL and account hint.
            throw new InvalidOperationException("Could not open the default browser for Sign in with ChatGPT.");
        }
    }

    /// <summary>
    /// Ignores unrelated requests and returns the first matching authorization code and optional client ID.
    /// </summary>
    private static async Task<(string Code, string? Client)> WaitForCallbackAsync(HttpListener listener, string state, CancellationToken cancellationToken)
    {
        while (true)
        {
            var context = await listener.GetContextAsync().WaitAsync(cancellationToken);
            var request = context.Request;
            using var response = context.Response;
            var query = request.QueryString;
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";

            // An unrelated loopback request must not end the pending sign-in or reset its timeout.
            if (!request.IsLocal || request.HttpMethod != "GET" || request.Headers["Host"] != Authority || request.Url?.AbsolutePath != CallbackPath
                || query.GetValues("state") is not [var receivedState] || receivedState != state)
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                continue;
            }

            // A denial ends this attempt even when a code is present. Reject duplicate codes and client IDs.
            string[]? clients = query.GetValues("client_id");
            if (query.GetValues("error") is not null || query.GetValues("code") is not [var code] || string.IsNullOrWhiteSpace(code)
                || clients is { Length: > 1 })
            {
                response.Close("ChatGPT authorization failed. You can close this tab."u8.ToArray(), true);
                throw new InvalidOperationException("ChatGPT authorization was not granted.");
            }

            response.Close("Return to Evelyn to see the login result. You can close this tab."u8.ToArray(), true);
            return (code, clients?[0]);
        }
    }

    /// <summary>
    /// Generates a URL-safe random value for one authorization attempt.
    /// </summary>
    private static string RandomValue() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
