using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class ChatGptAuthenticationSessionTests
{
    [Fact]
    public async Task LoginCoreAsync_TwoProviders_KeepIndependentLoginsAcrossSessions()
    {
        using var db = new AuthenticationDatabaseFixture();
        using var http = new OAuthHandler(HttpStatusCode.OK, "");
        var session = CreateSession(db, http);
        var registrations = new List<(string Host, string? Client, string? Hint)>();

        Task<(string Client, string Subject, JsonElement Tokens)> Authorize(HttpClient _, string host, string? client, string? hint, CancellationToken cancellationToken)
        {
            registrations.Add((host, client, hint));
            string account = client ?? $"client-{registrations.Count}";
            var tokens = JsonSerializer.SerializeToElement(new
            {
                access_token = $"access-{account}",
                refresh_token = $"refresh-{account}",
                id_token = $"id-{account}",
                expires_in = 3600,
                scope = "chatgpt.tokens.use.direct"
            });
            return Task.FromResult((account, $"subject-{account}", tokens));
        }

        await session.LoginCoreAsync("Personal", true, Authorize, default);
        Assert.Empty(http.Forms);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.AcquireTokenAsync("Work", default));
        await session.LoginCoreAsync("Work", true, Authorize, default);

        var restarted = CreateSession(db, http);
        Assert.Equal("access-client-1", await restarted.AcquireTokenAsync("PERSONAL", default));
        await restarted.LogoutAsync("personal", false, default);
        Assert.Contains("token=refresh-client-1", Assert.Single(http.Forms));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.AcquireTokenAsync("Personal", default));
        Assert.Equal("access-client-2", await restarted.AcquireTokenAsync("work", default));

        await restarted.LoginCoreAsync("Personal", true, Authorize, default);
        string host = registrations[0].Host;
        Assert.Equal((host, null, null), registrations[1]);
        Assert.Equal((host, "client-1", null), registrations[2]);
        await using var context = db.CreateDbContext();
        var records = await context.Credentials.Where(row => row.Category == CredentialCategory.Provider).ToListAsync();
        Assert.Equal(2, records.Count);
        Assert.All(records, row => Assert.Equal(CredentialStorageMethod.Unencrypted, row.StorageMethod));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LogoutAsync_RevocationFails_CompletesLocalCleanup(bool clear)
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.ServiceUnavailable, "");
        var session = CreateSession(db, http);

        await session.LogoutAsync("Plan", clear, default);

        Assert.Contains("token=original", Assert.Single(http.Forms));
        var row = await db.ReadAsync();
        if (clear)
        {
            Assert.Null(row);
        }
        else
        {
            var saved = JsonSerializer.Deserialize<JsonElement>(row!.Value);
            Assert.Equal("client", saved.GetProperty("Client").GetString());
            Assert.Equal("owner", saved.GetProperty("Subject").GetString());
            Assert.Equal(JsonValueKind.Null, saved.GetProperty("Tokens").ValueKind);
        }
    }

    [Fact]
    public async Task LogoutAsync_RevocationCancelled_StillRemovesLocalTokens()
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.OK, "");
        var session = CreateSession(db, http);

        await session.LogoutAsync("Plan", false, new CancellationToken(canceled: true));

        var saved = JsonSerializer.Deserialize<JsonElement>((await db.ReadAsync())!.Value);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("Tokens").ValueKind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LogoutAsync_Clear_RevokesOnceAndRemovesOnlySelectedRegistration(bool alreadySignedOut)
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.OK, "");
        var session = CreateSession(db, http);
        await using var context = db.CreateDbContext();
        context.Credentials.AddRange(
            new CredentialEntity
            {
                Id = Guid.NewGuid().ToString(),
                Category = CredentialCategory.Host,
                Key = "ChatGPT",
                Type = CredentialValueType.ChatGptHostId,
                StorageMethod = CredentialStorageMethod.Unencrypted,
                Value = "host"u8.ToArray()
            },
            new CredentialEntity
            {
                Id = Guid.NewGuid().ToString(),
                Category = CredentialCategory.Provider,
                Key = "OTHER",
                Type = CredentialValueType.ChatGptSession,
                StorageMethod = CredentialStorageMethod.Unencrypted,
                Value = "other"u8.ToArray()
            });
        await context.SaveChangesAsync();

        if (alreadySignedOut)
        {
            await session.LogoutAsync("Plan", false, default);
        }
        await session.LogoutAsync("plan", true, default);

        Assert.Contains("token=original", Assert.Single(http.Forms));
        Assert.Equal(["ChatGPT", "OTHER"], await context.Credentials.OrderBy(row => row.Key).Select(row => row.Key).ToArrayAsync());
    }

    [Fact]
    public async Task LogoutAsync_ClearUnreadableSession_DeletesCredentialDespiteSignOutFailure()
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.OK, "");
        var session = CreateSession(db, http);
        await using var context = db.CreateDbContext();
        var credential = await context.Credentials.SingleAsync();
        credential.Value = "invalid session"u8.ToArray();
        await context.SaveChangesAsync();

        await session.LogoutAsync("Plan", true, default);

        Assert.Null(await db.ReadAsync());
        Assert.Empty(http.Forms);
    }

    [Fact]
    public async Task AcquireTokenAsync_ValidLogin_ReadsWhileAnotherConnectionHoldsWriter()
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.OK, """{"access_token":"next","refresh_token":"rotated","expires_in":3600}""");
        var session = CreateSession(db, http);
        Assert.Equal("next", await session.AcquireTokenAsync("Plan", default));

        await using var context = db.CreateDbContext();
        await context.Database.OpenConnectionAsync();
        using var writer = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: false);
        var reads = Enumerable.Range(0, 8).Select(_ => Task.Run(() => session.AcquireTokenAsync("Plan", default)));
        string[] tokens = await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(tokens, token => Assert.Equal("next", token));
        Assert.Single(http.Forms);
    }

    [Fact]
    public async Task AcquireTokenAsync_ConcurrentRefresh_RotatesOnceAndLogoutRevokesReplacement()
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(HttpStatusCode.OK, """{"access_token":"next","refresh_token":"rotated","expires_in":3600}""");
        var first = CreateSession(db, http);
        var second = CreateSession(db, http);

        string[] tokens = await Task.WhenAll(first.AcquireTokenAsync("Plan", default), second.AcquireTokenAsync("PLAN", default));
        Assert.Equal(["next", "next"], tokens);
        Assert.Contains("refresh_token=original", Assert.Single(http.Forms));
        await second.LogoutAsync("plan", false, default);
        Assert.Contains("token=rotated", http.Forms[1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.AcquireTokenAsync("Plan", default));
        var saved = JsonSerializer.Deserialize<JsonElement>((await db.ReadAsync())!.Value);
        Assert.Equal("client", saved.GetProperty("Client").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("Tokens").ValueKind);
    }

    [Fact]
    public async Task AcquireTokenAsync_CancelledDuringRefresh_PersistsRotationBeforeReportingCancellation()
    {
        using var db = await CreateExpiredSessionAsync();
        using var cancellation = new CancellationTokenSource();
        using var http = new OAuthHandler(HttpStatusCode.OK, """{"access_token":"next","refresh_token":"rotated","expires_in":3600}""", cancellation.Cancel);
        var session = CreateSession(db, http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.AcquireTokenAsync("Plan", cancellation.Token));

        var restarted = CreateSession(db, http);
        Assert.Equal("next", await restarted.AcquireTokenAsync("Plan", default));
        Assert.Single(http.Forms);
        var saved = JsonSerializer.Deserialize<JsonElement>((await db.ReadAsync())!.Value);
        Assert.Equal("rotated", saved.GetProperty("Tokens").GetProperty("RefreshToken").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""", true)]
    [InlineData(HttpStatusCode.OK, """{"scope":"openid"}""", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", false)]
    public async Task AcquireTokenAsync_RefreshRejection_ClearsOnlyUnusableCredentials(HttpStatusCode status, string body, bool terminal)
    {
        using var db = await CreateExpiredSessionAsync();
        using var http = new OAuthHandler(status, body);
        var session = CreateSession(db, http);

        var error = await Record.ExceptionAsync(() => session.AcquireTokenAsync("Plan", default));

        Assert.IsType(terminal ? typeof(InvalidOperationException) : typeof(HttpRequestException), error);
        var saved = JsonSerializer.Deserialize<JsonElement>((await db.ReadAsync())!.Value);
        Assert.Equal(terminal, saved.GetProperty("Tokens").ValueKind == JsonValueKind.Null);
    }

    private static ChatGptAuthenticationSession CreateSession(AuthenticationDatabaseFixture db, OAuthHandler http) =>
        new(new CredentialStore(db), new CredentialProtection(_ => throw new NotSupportedException()), http, NullLogger<ChatGptAuthenticationSession>.Instance);

    private static async Task<AuthenticationDatabaseFixture> CreateExpiredSessionAsync()
    {
        var fixture = new AuthenticationDatabaseFixture();
        await using var db = fixture.CreateDbContext();
        db.Credentials.Add(new CredentialEntity
        {
            Id = Guid.NewGuid().ToString(),
            Category = CredentialCategory.Provider,
            Key = "PLAN",
            Type = CredentialValueType.ChatGptSession,
            StorageMethod = CredentialStorageMethod.Unencrypted,
            Value = """
                {"Client":"client","Subject":"owner",
                 "Tokens":{"AccessToken":"expired","RefreshToken":"original","Scope":"chatgpt.tokens.use.direct","IdToken":"id"}}
                """u8.ToArray()
        });
        await db.SaveChangesAsync();
        return fixture;
    }

    private sealed class OAuthHandler(HttpStatusCode status, string body, Action? onRequest = null) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Forms { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("auth.openai.com", request.RequestUri!.Host);
            Forms.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            onRequest?.Invoke();
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
