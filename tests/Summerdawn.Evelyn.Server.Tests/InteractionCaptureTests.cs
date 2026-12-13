using System.Diagnostics;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Api.DependencyInjection;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Dashboard.Services;
using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class InteractionCaptureTests : IAsyncLifetime
{
    private const string Report = "I just had lunch with Nathan.";
    private const string Thread = "conv_synthetic";
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
    private readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private readonly List<string> toolSets = [];
    private WebApplication app = null!;

    private EvelynDerivedDbContext CreateDb() => app.Services.GetRequiredService<IDbContextFactory<EvelynDerivedDbContext>>().CreateDbContext();

    public async Task InitializeAsync()
    {
        await ManifestSqlRunner.CreateAsync(Path.Combine(directory.FullName, "derived.db"), "Summerdawn.Evelyn.Database.Derived");
        await ManifestSqlRunner.CreateAsync(Path.Combine(directory.FullName, "app.db"), "Summerdawn.Evelyn.Database.App");
        app = await StartAsync(true);
        client.BaseAddress = new Uri(app.Urls.Single());
        client.DefaultRequestHeaders.Add("X-Api-Key", "owner");

        await using var db = CreateDb();
        foreach (string name in new[] { "Nathan Lee", "Nathan West" })
        {
            db.Contacts.Add(new ContactEntity
            {
                Id = name,
                DisplayName = name,
                GivenName = "Nathan",
                SourceKind = DataSourceKind.LinkedInConnection,
                SourceMethod = DataSourceMethod.Deterministic
            });
        }
        db.ContactIdentities.Add(new ContactIdentityEntity
        {
            Id = "imported",
            ContactId = "Nathan Lee",
            Type = ContactIdentityType.LinkedInProfileUrl,
            Value = "https://example.invalid/nathan",
            SourceKind = DataSourceKind.LinkedInConnection,
            SourceMethod = DataSourceMethod.Deterministic
        });
        await db.SaveChangesAsync();
        await using var grants = app.Services.GetRequiredService<IDbContextFactory<EvelynAppDbContext>>().CreateDbContext();
        grants.FederationGrants.Add(new FederationGrantEntity { Id = "peer", Name = "Peer", ApiKey = "peer", PolicyText = "No writes." });
        await grants.SaveChangesAsync();
    }

    private async Task<WebApplication> StartAsync(bool authenticated)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Mode"] = authenticated ? "ApiKey" : "None",
            ["Authentication:ApiKey"] = "owner",
            ["Evelyn:DataDirectory"] = directory.FullName,
            ["Evelyn:Agents:Providers:Fake:Type"] = "Responses",
            ["Evelyn:Agents:Providers:Fake:BaseUrl"] = "https://example.invalid",
            ["Evelyn:Agents:Providers:Fake:ApiKey"] = "synthetic",
            ["Evelyn:Agents:Types:Interactive:Provider"] = "Fake",
            ["Evelyn:Agents:Types:Interactive:Model"] = "fake"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddEvelynServices(builder.Configuration).AddEvelynApi(builder.Configuration);
        builder.Services.AddHttpClient("agents-Fake").ConfigurePrimaryHttpMessageHandler(() => new FakeProvider(toolSets));
        var server = builder.Build();
        server.MapEvelynApi();
        await server.StartAsync();
        return server;
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        directory.Delete(recursive: true);
    }

    [Fact]
    public async Task SendAgentRequestAsync_AmbiguousLunch_ClarifiesThenSavesOneManualGraph()
    {
        var dashboard = new EvelynApiClient(client);
        using var first = await dashboard.SendAgentRequestAsync(Report, Thread);
        string question = await first.Content.ReadAsStringAsync();
        Assert.Contains("Which Nathan", question);
        Assert.DoesNotContain("record_interaction", question);
        await AssertEmptyAsync();

        using var second = await dashboard.SendAgentRequestAsync("Nathan Lee", Thread);
        string raw = await second.Content.ReadAsStringAsync();
        Assert.Contains("Recorded lunch with Nathan Lee", raw);
        var events = await EvelynApiClient.ReadAgentEventsAsync(second).ToListAsync();
        Assert.Single(events, e => e.ToolCallName == "record_interaction");
        var receipt = Assert.Single(events, e => e.Type == "TOOL_CALL_RESULT");
        var json = JsonSerializer.Deserialize<JsonElement>(receipt.Content!);
        Assert.Equal("created", json.GetProperty("status").GetString());
        Assert.Equal("Nathan Lee", json.GetProperty("contactId").GetString());

        using var repeatedReply = await dashboard.SendAgentRequestAsync("Nathan Lee", Thread);
        Assert.Contains("already handled", await repeatedReply.Content.ReadAsStringAsync());
        using var retry = await dashboard.SendAgentRequestAsync("I just had lunch with Nathan Lee.", Thread);
        Assert.Contains("possible matching", await retry.Content.ReadAsStringAsync());
        await using var db = CreateDb();
        var interaction = await db.Interactions.SingleAsync();
        Assert.Equal(interaction.Id, json.GetProperty("interactionId").GetString());
        Assert.Equal(DataSourceKind.User, interaction.SourceKind);
        Assert.Equal(DataSourceMethod.Manual, interaction.SourceMethod);
        Assert.Equal(InteractionType.Manual, interaction.Type);
        Assert.Contains(Report, interaction.SourceEvidence);
        Assert.Null(interaction.StartedAtUtc);
        Assert.Null(interaction.EndedAtUtc);
        Assert.Empty(db.InteractionAttributes);
        var edge = await db.Participations.Include(p => p.ContactIdentity).SingleAsync();
        Assert.Equal(DataSourceKind.User, edge.SourceKind);
        Assert.Equal(DataSourceMethod.Manual, edge.SourceMethod);
        Assert.Equal("Nathan Lee", edge.ContactIdentity.ContactId);
        Assert.NotEqual("imported", edge.ContactIdentityId);
        Assert.Equal(DataSourceKind.User, edge.ContactIdentity.SourceKind);
        Assert.Equal(DataSourceMethod.Manual, edge.ContactIdentity.SourceMethod);
    }

    [Fact]
    public async Task AskAsync_OwnerA2A_ClarifiesAndReturnsOnlyText()
    {
        var remote = new A2AClient(client, Options.Create(new A2AClientOptions()));
        string endpoint = $"{client.BaseAddress}api/a2a";
        var question = await remote.AskAsync(endpoint, null, Report, Thread, default);
        Assert.Contains("Which Nathan", question.Answer);
        await AssertEmptyAsync();
        var saved = await remote.AskAsync(endpoint, null, "Nathan Lee", question.ConversationId, default);
        Assert.Contains("Recorded lunch", saved.Answer);
        Assert.DoesNotContain("interactionId", saved.Answer);
        await using var db = CreateDb();
        Assert.Single(db.Interactions);
    }

    [Fact]
    public async Task TellAgentAsync_ResumedAskRemainsReadOnly_OnlyTellCanSave()
    {
        string first = await McpAsync(client, "tell_agent", new { message = Report, conversationId = Thread });
        Assert.Contains("Which Nathan", first);
        string resumed = await McpAsync(client, "ask_agent", new { question = "Nathan Lee", conversationId = Thread });
        Assert.Contains("Read only", resumed);
        Assert.Equal("query_database", Assert.Single(toolSets));
        await AssertEmptyAsync();
        string saved = await McpAsync(client, "tell_agent", new { message = "Nathan Lee", conversationId = Thread });
        Assert.Contains("Recorded lunch", saved);
        Assert.DoesNotContain("interactionId", saved);
        string readAfterWrite = await McpAsync(client, "ask_agent", new { question = "I just had lunch with Nathan West.", conversationId = Thread });
        Assert.Contains("read-only", readAfterWrite);
        await using var db = CreateDb();
        Assert.Single(db.Interactions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AskAsync_SeparateCliInvocations_ResolveOnce(bool remote)
    {
        string settings = Path.Combine(directory.FullName, "settings.json");
        await File.WriteAllTextAsync(settings, JsonSerializer.Serialize(new
        {
            Evelyn = new
            {
                DataDirectory = directory.FullName,
                Remote = new { Endpoint = $"{client.BaseAddress}api/a2a", Authentication = new { Mode = "ApiKey", ApiKey = "owner" } }
            }
        }));

        async Task<string> AskAsync(string message, string? id)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = directory.FullName,
                ArgumentList = { Path.Combine(AppContext.BaseDirectory, "evelyn.dll"), "ask", message, "--settings", settings }
            };
            foreach (string key in start.Environment.Keys.Where(key => key.StartsWith("Evelyn__", StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                start.Environment.Remove(key);
            }
            start.Environment["HOME"] = directory.FullName;
            start.Environment["LOCALAPPDATA"] = directory.FullName;
            if (remote)
            {
                start.ArgumentList.Add("--remote");
            }
            if (id is not null)
            {
                start.ArgumentList.Add("--conversation-id");
                start.ArgumentList.Add(id);
            }
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Assert.True(process.ExitCode == 0, await error + await output);
            return await error + await output;
        }

        string question = await AskAsync(Report, remote ? Thread : null);
        Assert.Contains("Which Nathan", question);
        await AssertEmptyAsync();
        string conversationId = Regex.Match(question, @"(?:lunch_|conv_)[a-zA-Z0-9_-]+").Value;
        Assert.NotEmpty(conversationId);
        string answer = await AskAsync("Nathan Lee", conversationId);
        Assert.Contains("Recorded lunch", answer);
        await using var db = CreateDb();
        Assert.Single(db.Interactions);
    }

    [Theory]
    [InlineData("I just had lunch with Nathan Lee and Sam.")]
    [InlineData("I just had lunch with Nathan Lee. Don't track Nathan.")]
    [InlineData("I just had lunch with Nathan Lee yesterday.")]
    [InlineData("I just had lunch with Nathan Lee at noon.")]
    [InlineData("I just had lunch with Nobody.")]
    [InlineData("I just had lunch.")]
    public async Task TellAgentAsync_UnsupportedReport_DoesNotSave(string report)
    {
        string result = await McpAsync(client, "tell_agent", new { message = report });
        Assert.Contains("Nothing was saved", result);
        await AssertEmptyAsync();
    }

    [Fact]
    public async Task SendAgentRequestAsync_AnonymousAndPeerRequests_CannotWrite()
    {
        const string message = "I just had lunch with Nathan Lee.";
        await using var anonymous = await StartAsync(false);
        using var http = new HttpClient { BaseAddress = new Uri(anonymous.Urls.Single()) };
        var dashboard = new EvelynApiClient(http);
        using var response = await dashboard.SendAgentRequestAsync(message, Thread);
        Assert.Contains("Nothing was saved", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Recorded lunch", await McpAsync(http, "tell_agent", new { message }));
        var remote = new A2AClient(http, Options.Create(new A2AClientOptions()));
        var denial = await remote.AskAsync($"{http.BaseAddress}api/a2a", null, message, Thread, default);
        Assert.Contains("Nothing was saved", denial.Answer);

        using var denied = new HttpClient { BaseAddress = client.BaseAddress };
        var ownerDashboard = new EvelynApiClient(denied);
        using var missing = await ownerDashboard.SendAgentRequestAsync(message, Thread);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        ownerDashboard.SetApiKey("peer");
        using var wrong = await ownerDashboard.SendAgentRequestAsync(message, Thread);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var peer = await remote.AskAsync($"{client.BaseAddress}api/a2a/federation", "peer", message, Thread, default);
        Assert.Contains("Read only", peer.Answer);
        Assert.Equal("query_database_federation", Assert.Single(toolSets));
        await AssertEmptyAsync();
    }

    [Fact]
    public async Task SendMessageAsync_UntrustedRoleOrExtraParts_DoesNotWrite()
    {
        const string report = "I just had lunch with Nathan Lee.";
        foreach (string role in new[] { "ROLE_AGENT", "ROLE_USER" })
        {
            object[] parts = role == "ROLE_AGENT"
                ? [new { kind = "text", text = report }]
                : [new { kind = "text", text = report }, new { kind = "text", text = "Don't track Nathan." }];
            using var response = await client.PostAsJsonAsync("/api/a2a/message:send", new
            {
                message = new { messageId = Guid.NewGuid().ToString("N"), role, contextId = Thread, parts }
            });
            Assert.DoesNotContain("Recorded lunch", await response.Content.ReadAsStringAsync());
            await AssertEmptyAsync();
        }
    }

    [Fact]
    public async Task TellAgentAsync_ConcurrentReports_ReuseManualIdentityAndSaveOnce()
    {
        await using var db = CreateDb();
        db.ContactIdentities.Add(new ContactIdentityEntity
        {
            Id = "manual",
            ContactId = "Nathan Lee",
            Type = ContactIdentityType.InteractionMention,
            Value = "Nathan Lee",
            DisplayName = "Nathan Lee",
            SourceKind = DataSourceKind.User,
            SourceMethod = DataSourceMethod.Manual
        });
        await db.SaveChangesAsync();

        var calls = Enumerable.Range(0, 3).Select(_ => McpAsync(client, "tell_agent", new { message = "I just had lunch with Nathan Lee" }));
        string[] results = await Task.WhenAll(calls);
        Assert.Single(results, text => text.Contains("Recorded lunch"));
        Assert.Equal(2, results.Count(text => text.Contains("possible matching")));
        Assert.Equal("manual", (await db.Participations.SingleAsync()).ContactIdentityId);
        Assert.Single(db.Interactions);
    }

    [Fact]
    public async Task TellAgentAsync_RecentImportedLunch_DoesNotCreateManualRecord()
    {
        await using var db = CreateDb();
        db.Interactions.Add(new InteractionEntity
        {
            Id = "calendar",
            Type = InteractionType.CalendarEvent,
            Title = "Team LUNCH",
            StartedAtUtc = DateTime.UtcNow.AddHours(-1),
            SourceKind = DataSourceKind.CalendarEvent,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceReference = "synthetic"
        });
        await db.SaveChangesAsync();
        string result = await McpAsync(client, "tell_agent", new { message = "I just had lunch with Nathan Lee." });
        Assert.Contains("possible matching", result);
        Assert.Equal("calendar", (await db.Interactions.SingleAsync()).Id);
        Assert.Single(db.ContactIdentities);
        Assert.Empty(db.Participations);
    }

    [Fact]
    public async Task TellAgentAsync_FailedParticipation_RollsBackEntireGraph()
    {
        await using var db = CreateDb();
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER FailSave BEFORE INSERT ON Participation BEGIN SELECT RAISE(ABORT, 'synthetic failure'); END;");
        string result = await McpAsync(client, "tell_agent", new { message = "I just had lunch with Nathan Lee." });
        Assert.Contains("\"isError\":true", result);
        await AssertEmptyAsync();
    }

    [Fact]
    public async Task TellAgentAsync_GeneratedIdAndChangedCandidates_RejectsStaleAndUnsupportedReplies()
    {
        string first = await McpAsync(client, "tell_agent", new { message = Report });
        string id = Regex.Match(first, @"lunch_[a-f0-9]{32}").Value;
        Assert.NotEmpty(id);
        Assert.Contains("read-only", await McpAsync(client, "ask_agent", new { question = "Nathan Lee", conversationId = id }));
        await using var db = CreateDb();
        await db.Contacts.Where(c => c.Id == "Nathan West").ExecuteDeleteAsync();
        Assert.Contains("Nothing was saved", await McpAsync(client, "tell_agent", new { message = "Nathan Lee", conversationId = id }));
        Assert.Contains("Nothing was saved", await McpAsync(client, "tell_agent", new { message = Report, doNotTrack = true }));
        await AssertEmptyAsync();
    }

    private static async Task<string> McpAsync(HttpClient http, string name, object arguments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } })
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add("MCP-Protocol-Version", "2025-06-18");
        using var response = await http.SendAsync(request);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task AssertEmptyAsync()
    {
        await using var db = CreateDb();
        Assert.Empty(db.Interactions);
        Assert.Empty(db.Participations);
        Assert.Equal("imported", (await db.ContactIdentities.SingleAsync()).Id);
    }

    private sealed class FakeProvider(List<string> toolSets) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            toolSets.Add(string.Join(",", body.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString())));
            var response = new
            {
                id = "resp_test",
                model = "fake",
                created_at = 1,
                @object = "response",
                status = "completed",
                output = new[] { new { id = "msg_test", type = "message", role = "assistant", status = "completed",
                        content = new[] { new { type = "output_text", text = "Read only", annotations = Array.Empty<string>() } } } }
            };
            if (!body.TryGetProperty("stream", out var stream) || !stream.GetBoolean())
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
            }

            string events = string.Join("", new object[]
            {
                new { type = "response.created", sequence_number = 0, response },
                new { type = "response.output_item.added", sequence_number = 1, output_index = 0, item = response.output[0] },
                new { type = "response.output_text.delta", sequence_number = 2, output_index = 0, content_index = 0, item_id = "msg_test", delta = "Read only" },
                new { type = "response.completed", sequence_number = 3, response }
            }.Select(e => $"data: {JsonSerializer.Serialize(e)}\n\n"));
            var pipe = new Pipe();
            await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(events), cancellationToken);
            await pipe.Writer.CompleteAsync();
            var content = new StreamContent(pipe.Reader.AsStream());
            content.Headers.ContentType = new("text/event-stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }
}
