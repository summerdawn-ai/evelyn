using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Azure.Identity;

using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Clients.Microsoft;

public sealed class MicrosoftAuthenticationSessionTests : IDisposable
{
    private const string ClientId = "cfd41d5c-3902-4a98-8d74-f6a548a16270";
    private const string TenantId = "11111111-1111-1111-1111-111111111111";
    private const string ObjectId = "22222222-2222-2222-2222-222222222222";
    private const string Scopes = "https://graph.microsoft.com/User.Read https://graph.microsoft.com/Contacts.Read " +
        "https://graph.microsoft.com/Mail.Read https://graph.microsoft.com/Calendars.Read";

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"evelyn-auth-test-{Guid.NewGuid():N}");
    private readonly IdentityHandler handler = new();
    private readonly HttpClient browser = new();
    private Task<HttpResponseMessage>? browserCallback;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_PersistsAccountAndTokenForAnotherInstance_ThenLogoutRequiresLogin(bool deviceCode)
    {
        string? userCode = null;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using (var session = CreateSession())
        {
            if (deviceCode)
            {
                await session.LoginAsync(result =>
                {
                    userCode = result.UserCode;
                    return Task.CompletedTask;
                }, cancellation.Token);
                Assert.Equal("TEST-CODE", userCode);
            }
            else
            {
                await session.LoginBrowserAsync(cancellation.Token);
                await CompleteBrowserCallbackAsync();
                Assert.Equal("localhost", new Uri(handler.AuthorizationParameters["redirect_uri"]).Host);
                Assert.Equal("S256", handler.AuthorizationParameters["code_challenge_method"]);
                Assert.Equal("authorization_code", handler.TokenParameters["grant_type"]);
                Assert.Equal("fixture-code", handler.TokenParameters["code"]);
                string challenge = EncodeBytes(SHA256.HashData(Encoding.ASCII.GetBytes(handler.TokenParameters["code_verifier"])));
                Assert.Equal(challenge, handler.AuthorizationParameters["code_challenge"]);
            }

            Assert.Equal("fixture-access-token", (await session.AcquireTokenAsync()).Token);
        }

        using (var session = CreateSession())
        {
            Assert.Equal("fixture-access-token", (await session.AcquireTokenAsync()).Token);
            Assert.Equal(1, handler.TokenRequestCount);

            await session.LogoutAsync();

            await Assert.ThrowsAsync<AuthenticationFailedException>(() => session.AcquireTokenAsync());
            Assert.Empty(await handler.LastApplication!.GetAccountsAsync());
        }

        using (var session = CreateSession())
        {
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => session.AcquireTokenAsync());
        }
    }

    [Fact]
    public async Task AcquireTokenAsync_WhenBindingDoesNotMatchCachedAccount_RequiresLogin()
    {
        using var session = CreateSession();
        await session.LoginAsync(_ => Task.CompletedTask);
        await File.WriteAllTextAsync(Path.Combine(directory, "test.account"), "another-account");

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => session.AcquireTokenAsync());
        Assert.Equal(1, handler.TokenRequestCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_WhenCancelled_DoesNotBindAccount(bool deviceCode)
    {
        using var session = CreateSession();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            deviceCode
                ? session.LoginAsync(_ => Task.CompletedTask, new CancellationToken(true))
                : session.LoginBrowserAsync(new CancellationToken(true)));

        Assert.False(File.Exists(Path.Combine(directory, "test.account")));
        Assert.Equal(0, handler.TokenRequestCount);
    }

    [Fact]
    public async Task LoginBrowserAsync_WhenCallbackStateDoesNotMatch_DoesNotBindAccountOrExchangeCode()
    {
        using var session = CreateSession(invalidState: true);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        var exception = await Assert.ThrowsAsync<MsalClientException>(() => session.LoginBrowserAsync(cancellation.Token));
        await CompleteBrowserCallbackAsync();

        Assert.Equal("state_mismatch", exception.ErrorCode);
        Assert.False(File.Exists(Path.Combine(directory, "test.account")));
        Assert.Equal(0, handler.TokenRequestCount);
    }

    private MicrosoftAuthenticationSession CreateSession(bool invalidState = false)
    {
        var application = PublicClientApplicationBuilder.Create(ClientId)
            .WithAuthority(AzureCloudInstance.AzurePublic, "common")
            .WithRedirectUri("http://localhost")
            .WithInstanceDiscovery(false)
            .WithHttpClientFactory(handler)
            .Build();
        handler.LastApplication = application;
        var options = Options.Create(new MicrosoftAuthenticationOptions { UserId = "user@example.com", CacheDirectory = directory, CacheName = "test" });
        var browserOptions = new SystemWebViewOptions
        {
            OpenBrowserAsync = authorizationUri =>
            {
                handler.AuthorizationParameters = ParseParameters(authorizationUri.Query);
                // MSAL opens the browser before starting its listener, so browser navigation must run independently.
                browserCallback = SendBrowserCallbackAsync(invalidState);
                return Task.CompletedTask;
            },
        };
        return new MicrosoftAuthenticationSession(application, options, () =>
        {
            Directory.CreateDirectory(directory);
            // Only synthetic tokens are stored here; bypass OS keyrings to keep this unit test portable.
            var storage = new StorageCreationPropertiesBuilder("test.cache", directory).WithUnprotectedFile().Build();
            return MsalCacheHelper.CreateAsync(storage);
        }, browserOptions, NullLogger<MicrosoftAuthenticationSession>.Instance);
    }

    private async Task<HttpResponseMessage> SendBrowserCallbackAsync(bool invalidState)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var parameters = handler.AuthorizationParameters;
        var callbackParameters = new Dictionary<string, string>
        {
            ["code"] = "fixture-code",
            ["state"] = invalidState ? "wrong-state" : parameters["state"],
        };
        bool formPost = parameters.GetValueOrDefault("response_mode") == "form_post";
        var callback = new UriBuilder(parameters["redirect_uri"]);
        if (!formPost)
        {
            callback.Query = string.Join('&', callbackParameters.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));
        }

        while (true)
        {
            using var request = new HttpRequestMessage(formPost ? HttpMethod.Post : HttpMethod.Get, callback.Uri);
            if (formPost)
            {
                request.Content = new FormUrlEncodedContent(callbackParameters);
            }

            try
            {
                return await browser.SendAsync(request, cancellation.Token);
            }
            catch (HttpRequestException exception) when (exception.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10), cancellation.Token);
            }
        }
    }

    private async Task CompleteBrowserCallbackAsync()
    {
        Assert.NotNull(browserCallback);
        using var response = await browserCallback;
        response.EnsureSuccessStatusCode();
    }

    public void Dispose()
    {
        handler.Dispose();
        browser.Dispose();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class IdentityHandler : HttpMessageHandler, IMsalHttpClientFactory
    {
        public int TokenRequestCount { get; private set; }
        public IPublicClientApplication? LastApplication { get; set; }
        public Dictionary<string, string> AuthorizationParameters { get; set; } = [];
        public Dictionary<string, string> TokenParameters { get; private set; } = [];

        public HttpClient GetHttpClient() => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            object payload;
            if (path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
            {
                payload = new
                {
                    authorization_endpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize",
                    token_endpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/token",
                    device_authorization_endpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/devicecode",
                    issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0",
                };
            }
            else if (path.EndsWith("/devicecode", StringComparison.Ordinal))
            {
                payload = new
                {
                    device_code = "fixture-device-code",
                    user_code = "TEST-CODE",
                    verification_uri = "https://microsoft.com/devicelogin",
                    expires_in = 900,
                    interval = 1,
                    message = "Synthetic device-code instructions.",
                };
            }
            else if (path.EndsWith("/token", StringComparison.Ordinal))
            {
                TokenRequestCount++;
                TokenParameters = ParseParameters(await request.Content!.ReadAsStringAsync(cancellationToken));
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                string idToken = $"{Encode(new { alg = "none" })}.{Encode(new
                {
                    aud = ClientId,
                    iss = $"https://login.microsoftonline.com/{TenantId}/v2.0",
                    tid = TenantId,
                    oid = ObjectId,
                    sub = ObjectId,
                    preferred_username = "user@example.com",
                    name = "Test User",
                    iat = now,
                    exp = now + 3600,
                })}.fixture";
                payload = new
                {
                    token_type = "Bearer",
                    scope = Scopes,
                    expires_in = 3600,
                    access_token = "fixture-access-token",
                    refresh_token = "fixture-refresh-token",
                    id_token = idToken,
                    client_info = Encode(new { uid = ObjectId, utid = TenantId }),
                };
            }
            else
            {
                throw new InvalidOperationException($"Unexpected identity request to '{request.RequestUri}'.");
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
            };
        }

        private static string Encode(object value) =>
            EncodeBytes(JsonSerializer.SerializeToUtf8Bytes(value));
    }

    private static string EncodeBytes(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static Dictionary<string, string> ParseParameters(string value) => value.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(part => part.Split('=', 2))
        .ToDictionary(pair => Uri.UnescapeDataString(pair[0].Replace('+', ' ')), pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')));
}
