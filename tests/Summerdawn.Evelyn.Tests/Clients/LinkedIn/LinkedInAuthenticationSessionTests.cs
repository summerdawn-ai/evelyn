using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class LinkedInAuthenticationSessionTests
{
    [Fact]
    public async Task LoginCoreAsync_ValidProfile_PreservesAccountIsolationAndSupportsReconnectAndLogout()
    {
        await using var database = await AppDatabaseFixture.CreateAsync();
        using var client = new HttpClient(new LinkedInHandler());
        var options = new LinkedInConnectorOptions { UserId = "alice" };
        var session = new LinkedInAuthenticationSession(client, Options.Create(options), new CredentialStore(database.CreateDbContextFactory()),
            new CredentialProtection(_ => throw new InvalidOperationException()), NullLogger<LinkedInAuthenticationSession>.Instance);

        Task LoginAsync(string code) => session.LoginCoreAsync((scope, _) =>
        {
            Assert.Equal("r_dma_portability_3rd_party", scope);
            return Task.FromResult(code);
        }, unencrypted: true);

        // An environment token must not change the default login type.
        options.Credential.AccessToken = "unused";
        await LoginAsync("first");
        await Assert.ThrowsAsync<HttpRequestException>(() => LoginAsync("denied"));
        Assert.Equal("first", await session.GetAccessTokenAsync(default));
        options.UserId = "another-user";
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.GetAccessTokenAsync(default));
        options.UserId = "alice";

        await using (var db = database.CreateDbContext())
        {
            var row = await db.Credentials.SingleAsync();
            var payload = JsonNode.Parse(row.Value)!;
            payload["ExpiresAt"] = DateTimeOffset.UtcNow.AddMinutes(-1);
            row.Value = JsonSerializer.SerializeToUtf8Bytes(payload);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.GetAccessTokenAsync(default));
        await LoginAsync("second");
        Assert.Equal("second", await session.GetAccessTokenAsync(default));
        await session.LogoutAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.GetAccessTokenAsync(default));
    }

    [Fact]
    public async Task LoginCoreAsync_DefaultCredential_UsesSavedLoginForInitialAndIncrementalImports()
    {
        await using var database = await PipelineDatabaseFixture.CreateAsync();
        string path = Path.Combine(database.DirectoryPath, "app.db");
        await ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.App");
        await ManifestSqlRunner.MigrateAsync(path, "Summerdawn.Evelyn.Database.App");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:DataDirectory"] = database.DirectoryPath,
            ["Evelyn:Connectors:LinkedIn:UserId"] = "alice",
            ["Evelyn:Connectors:LinkedIn:Filter:Resources:0"] = "Connections",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);
        services.AddHttpClient<LinkedInAuthenticationSession>().ConfigurePrimaryHttpMessageHandler(() => new LinkedInHandler());
        services.AddHttpClient<LinkedInDmaPageClient>().ConfigurePrimaryHttpMessageHandler(() => new LinkedInHandler());
        using var provider = services.BuildServiceProvider();
        var session = provider.GetRequiredService<LinkedInAuthenticationSession>();
        await session.LoginCoreAsync((_, _) => Task.FromResult("accepted"), unencrypted: !OperatingSystem.IsWindows());

        var pipeline = provider.GetRequiredService<PipelineOrchestrator>();
        await pipeline.RunLinkedInImportAsync();
        await pipeline.RunLinkedInImportAsync();

        var repository = new SqliteEvelynRawRepositoryForImport(Path.Combine(database.DirectoryPath, "raw.db"));
        var run = await repository.LoadLatestRunAsync("LinkedInConnection", ["Completed"]);
        Assert.NotNull(run);
        using var details = JsonDocument.Parse(run.DetailsJson);
        Assert.Equal(JsonValueKind.String, details.RootElement.GetProperty("incrementalBaselineUtc").ValueKind);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ValidLogin_ReadsWhileAnotherConnectionHoldsWriter()
    {
        using var database = new AuthenticationDatabaseFixture();
        using var client = new HttpClient(new LinkedInHandler());
        var session = new LinkedInAuthenticationSession(client, Options.Create(new LinkedInConnectorOptions { UserId = "alice" }), new CredentialStore(database),
            new CredentialProtection(_ => throw new InvalidOperationException()), NullLogger<LinkedInAuthenticationSession>.Instance);
        await session.LoginCoreAsync((_, _) => Task.FromResult("accepted"), unencrypted: true);

        await using var context = database.CreateDbContext();
        await context.Database.OpenConnectionAsync();
        using var writer = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: false);
        var reads = Enumerable.Range(0, 8).Select(_ => Task.Run(() => session.GetAccessTokenAsync(default)));
        string[] tokens = await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(tokens, token => Assert.Equal("accepted", token));
    }

    [Fact]
    public async Task GetAccessTokenAsync_ManualCredential_UsesConfiguredTokenAndRejectsSessionCommands()
    {
        var options = new LinkedInConnectorOptions { UserId = "alice", Credential = new() { Type = "AccessTokenCredential", AccessToken = "manual" } };
        using var client = new HttpClient(new LinkedInHandler());
        var session = new LinkedInAuthenticationSession(client, Options.Create(options), null!, null!, NullLogger<LinkedInAuthenticationSession>.Instance);
        Assert.Equal("manual", await session.GetAccessTokenAsync(default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LoginBrowserAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LogoutAsync());
    }

    private sealed class LinkedInHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("https://auth.summerdawn.ai/linkedin/oauth/token", request.RequestUri!.AbsoluteUri);
                Assert.Null(request.Headers.Authorization);
                string form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.StartsWith("grant_type=authorization_code&code=", form);
                string code = form.Split('=').Last();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"access_token":"{{code}}","token_type":"Bearer","expires_in":3600}"""),
                };
            }

            Assert.Equal("api.linkedin.com", request.RequestUri!.Host);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            if (request.Headers.Authorization.Parameter == "denied")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }
            if (request.RequestUri.Query.Contains("domain=CONNECTIONS", StringComparison.Ordinal))
            {
                Assert.Equal("accepted", request.Headers.Authorization.Parameter);
                const string page = """
                    {"elements":[{"snapshotData":[{"URL":"https://www.linkedin.com/in/example","First Name":"Test","Last Name":"Contact","Connected On":"20 May 2026"}]}]}
                    """;
                string body = request.RequestUri.Query.Contains("start=0", StringComparison.Ordinal) ? page : """{"elements":[]}""";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"elements":[{"snapshotData":[{"First Name":"Alice","Last Name":"Example"}]}]}"""),
            };
        }
    }
}
