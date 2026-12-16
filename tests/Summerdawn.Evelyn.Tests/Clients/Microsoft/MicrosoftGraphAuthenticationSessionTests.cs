using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Azure.Identity;

using Microsoft.Identity.Client;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class MicrosoftGraphAuthenticationSessionTests : IDisposable
{
    private const string ClientId = "cfd41d5c-3902-4a98-8d74-f6a548a16270";
    private const string TenantId = "11111111-1111-1111-1111-111111111111";
    private const string ObjectId = "22222222-2222-2222-2222-222222222222";
    private const string Scopes = "https://graph.microsoft.com/User.Read https://graph.microsoft.com/Contacts.Read " +
        "https://graph.microsoft.com/Mail.Read https://graph.microsoft.com/Calendars.Read";

    private readonly AuthenticationDatabaseFixture database = new();
    private readonly IdentityHandler handler = new();
    private readonly HttpClient browser = new();
    private readonly TaskCompletionSource browserOpened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task<HttpResponseMessage>? browserCallback;

    [Fact]
    public async Task LoginAsync_Twice_ReplacesAccountAndKeepsOneCredentialRow()
    {
        using var session = CreateSession();
        await session.LoginAsync(_ => Task.CompletedTask, unencrypted: true);
        var original = (await database.ReadAsync())!;
        handler.AccountObjectId = "33333333-3333-3333-3333-333333333333";
        await session.LoginAsync(_ => Task.CompletedTask, unencrypted: true);

        var saved = (await database.ReadAsync())!;
        Assert.Equal(original.Id, saved.Id);
        Assert.Equal(original.CreatedUtc, saved.CreatedUtc);
        Assert.Equal(CredentialCategory.Connector, saved.Category);
        Assert.Equal("Microsoft", saved.Key);
        Assert.Equal(CredentialValueType.MsalCache, saved.Type);
        Assert.Equal(CredentialStorageMethod.Unencrypted, saved.StorageMethod);
        Assert.Contains("fixture-refresh-token", Encoding.UTF8.GetString(saved.Value));
        var account = Assert.Single(await handler.LastApplication!.GetAccountsAsync());
        Assert.Contains(handler.AccountObjectId, account.HomeAccountId.Identifier);

        await using var context = database.CreateDbContext();
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT Category || ':' || Type || ':' || StorageMethod FROM Credential";
        Assert.Equal("Connector:MsalCache:Unencrypted", await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task LoginAsync_WhenCancelled_PreservesPreviousSession()
    {
        using var session = CreateSession();
        await session.LoginAsync(_ => Task.CompletedTask, unencrypted: true);
        var original = (await database.ReadAsync())!;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.LoginAsync(_ => Task.CompletedTask, unencrypted: true, new CancellationToken(true)));

        Assert.Equal(original.Value, (await database.ReadAsync())!.Value);
        Assert.Equal("fixture-access-token", (await session.AcquireTokenAsync()).Token);
    }

    [Fact]
    public async Task AcquireTokenAsync_ConcurrentInstances_PersistOneRefreshAndReuseItAfterRestart()
    {
        using (var session = CreateSession())
        {
            await session.LoginAsync(_ => Task.CompletedTask, unencrypted: true);
        }
        await using (var context = database.CreateDbContext())
        {
            var credential = await context.Credentials.SingleAsync();
            var document = JsonNode.Parse(credential.Value)!;
            foreach (var entry in document["AccessToken"]!.AsObject())
            {
                entry.Value!["expires_on"] = "0";
                entry.Value["extended_expires_on"] = "0";
            }
            credential.Value = Encoding.UTF8.GetBytes(document.ToJsonString());
            await context.SaveChangesAsync();
        }
        handler.AccessToken = "refreshed-access-token";
        handler.RefreshToken = "refreshed-refresh-token";
        handler.TokenDelay = TimeSpan.FromMilliseconds(150);
        using var first = CreateSession();
        using var second = CreateSession();

        var tokens = await Task.WhenAll(Task.Run(() => first.AcquireTokenAsync()), Task.Run(() => second.AcquireTokenAsync()));

        Assert.All(tokens, token => Assert.Equal(handler.AccessToken, token.Token));
        Assert.Equal(2, handler.TokenRequestCount);
        Assert.Contains(handler.RefreshToken, Encoding.UTF8.GetString((await database.ReadAsync())!.Value));
        using var restarted = CreateSession();
        Assert.Equal(handler.AccessToken, (await restarted.AcquireTokenAsync()).Token);
        Assert.Equal(2, handler.TokenRequestCount);
    }

    [Fact]
    public async Task LoginAsync_WithWindowsProtection_PersistsEncryptedCacheAndReusesIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        using (var session = CreateSession())
        {
            await session.LoginAsync(_ => Task.CompletedTask);
        }
        var credential = (await database.ReadAsync())!;
        Assert.Equal(CredentialStorageMethod.WindowsProtected, credential.StorageMethod);
        Assert.DoesNotContain("fixture-refresh-token", Encoding.UTF8.GetString(credential.Value));
        using var restarted = CreateSession();
        Assert.Equal("fixture-access-token", (await restarted.AcquireTokenAsync()).Token);
        await restarted.LogoutAsync();
        Assert.Null(await database.ReadAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoginAsyncAndLoginBrowserAsync_PersistAccountAndTokenForAnotherInstance_ThenLogoutRequiresLogin(bool deviceCode)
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
                }, unencrypted: true, cancellation.Token);
                Assert.Equal("TEST-CODE", userCode);
            }
            else
            {
                await session.LoginBrowserAsync(unencrypted: true, cancellation.Token);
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
    public async Task AcquireTokenAsync_WhenClientIdChanges_RequiresLogin()
    {
        using var session = CreateSession();
        await session.LoginAsync(_ => Task.CompletedTask, unencrypted: true);
        using var changedSession = CreateSession(clientId: "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => changedSession.AcquireTokenAsync());
        Assert.Equal(1, handler.TokenRequestCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoginAsyncAndLoginBrowserAsync_WhenCancelled_DoesNotBindAccount(bool deviceCode)
    {
        using var session = CreateSession();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            deviceCode
                ? session.LoginAsync(_ => Task.CompletedTask, cancellationToken: new CancellationToken(true))
                : session.LoginBrowserAsync(cancellationToken: new CancellationToken(true)));

        Assert.Null(await database.ReadAsync());
        Assert.Equal(0, handler.TokenRequestCount);
    }

    [Fact]
    public async Task LoginBrowserAsync_WhenCallbackStateDoesNotMatch_DoesNotBindAccountOrExchangeCode()
    {
        using var session = CreateSession(invalidState: true);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        var login = session.LoginBrowserAsync(cancellationToken: cancellation.Token);
        await browserOpened.Task.WaitAsync(cancellation.Token);
        Assert.NotNull(browserCallback);
        using var response = await browserCallback;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // MSAL keeps listening for a valid callback after rejecting a mismatched state.
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => login);
        Assert.Null(await database.ReadAsync());
        Assert.Equal(0, handler.TokenRequestCount);
    }

    private MicrosoftGraphAuthenticationSession CreateSession(bool invalidState = false, string clientId = ClientId)
    {
        var application = PublicClientApplicationBuilder.Create(clientId)
            .WithAuthority(AzureCloudInstance.AzurePublic, "common")
            .WithRedirectUri("http://localhost")
            .WithInstanceDiscovery(false)
            .WithHttpClientFactory(handler)
            .Build();
        handler.LastApplication = application;
        var browserOptions = new SystemWebViewOptions
        {
            OpenBrowserAsync = authorizationUri =>
            {
                handler.AuthorizationParameters = ParseParameters(authorizationUri.Query);
                // MSAL opens the browser before starting its listener, so browser navigation must run independently.
                browserCallback = SendBrowserCallbackAsync(invalidState);
                browserOpened.SetResult();
                return Task.CompletedTask;
            },
        };
        return new MicrosoftGraphAuthenticationSession(application, new CredentialStore(database),
            new CredentialProtection(_ => throw new InvalidOperationException("Unencrypted login must not access an OS keyring.")),
            browserOptions, NullLogger<MicrosoftGraphAuthenticationSession>.Instance);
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
        database.Dispose();
    }

    private sealed class IdentityHandler : HttpMessageHandler, IMsalHttpClientFactory
    {
        public string AccountObjectId { get; set; } = ObjectId;
        public string AccessToken { get; set; } = "fixture-access-token";
        public string RefreshToken { get; set; } = "fixture-refresh-token";
        public TimeSpan TokenDelay { get; set; }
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
                await Task.Delay(TokenDelay, cancellationToken);
                TokenParameters = ParseParameters(await request.Content!.ReadAsStringAsync(cancellationToken));
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                string idToken = $"{Encode(new { alg = "none" })}.{Encode(new
                {
                    aud = ClientId,
                    iss = $"https://login.microsoftonline.com/{TenantId}/v2.0",
                    tid = TenantId,
                    oid = AccountObjectId,
                    sub = AccountObjectId,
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
                    access_token = AccessToken,
                    refresh_token = RefreshToken,
                    id_token = idToken,
                    client_info = Encode(new { uid = AccountObjectId, utid = TenantId }),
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
