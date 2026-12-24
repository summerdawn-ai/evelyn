using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.Assistant;

public sealed class AssistantServiceTests
{
    [Fact]
    public async Task AskAsync_AfterRestart_ReplaysCompletedToolTurnWithoutProviderContinuation()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var requests = new List<JsonElement>();
        AssistantResult first;
        await using (var services = CreateServices(fixture, requests))
        {
            first = await services.GetRequiredService<AssistantService>().AskAsync("List my peers");
        }

        await using var db = fixture.CreateDbContext();
        var originalIds = await db.ConversationMessages.OrderBy(m => m.Sequence).Select(m => m.Id).ToListAsync();
        await using var restarted = CreateServices(fixture, requests);
        var next = await restarted.GetRequiredService<AssistantService>().AskAsync("How many?", first.ConversationId);

        Assert.Equal(first.ConversationId, next.ConversationId);
        Assert.Equal(3, requests.Count);
        foreach (var request in requests)
        {
            Assert.False(request.GetProperty("store").GetBoolean());
            Assert.False(request.TryGetProperty("conversation", out _));
            Assert.False(request.TryGetProperty("previous_response_id", out _));
        }

        foreach (var request in requests.Skip(1))
        {
            var input = request.GetProperty("input").EnumerateArray().ToArray();
            Assert.Single(input, item => item.ToString().Contains("List my peers", StringComparison.Ordinal));
            var call = Assert.Single(input, item => item.TryGetProperty("type", out var type) && type.GetString() == "function_call");
            Assert.Equal("call_peers", call.GetProperty("call_id").GetString());
            var output = Assert.Single(input, item => item.TryGetProperty("type", out var type) && type.GetString() == "function_call_output");
            Assert.Equal("call_peers", output.GetProperty("call_id").GetString());
            Assert.Contains("listed", output.GetProperty("output").ToString());
        }

        var messages = await db.ConversationMessages.OrderBy(m => m.Sequence).ToListAsync();
        Assert.Equal(originalIds, messages.Take(4).Select(m => m.Id));
        Assert.Null(messages[0].ParentMessageId);
        Assert.Equal(messages.SkipLast(1).Select(m => m.Id), messages.Skip(1).Select(m => m.ParentMessageId));
        Assert.Equal(["user", "assistant", "tool", "assistant", "user", "assistant"], messages.Select(m => m.Role));
        Assert.Equal("How many?", messages[4].Text);
    }

#pragma warning disable MAAI001 // Agent Framework session storage is experimental.
    [Fact]
    public async Task AskAsync_SameSessionId_IsolatesAgentsAndGrants()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await using var services = CreateServices(fixture, []);
        var assistant = services.GetRequiredService<AssistantService>();
        var first = await assistant.AskAsync("List my peers");
        var factory = services.GetRequiredService<IAIAgentFactory>();
        var agent = await factory.CreateAsync(AgentKeys.Assistant, services);
        var federation = await factory.CreateAsync(AgentKeys.Federation, services);
        var sessions = services.GetRequiredService<AgentSessionStore>();
        var key = new AgentSessionStoreKey(first.ConversationId).WithPartition("isolation", "owner");
        Assert.NotNull(await sessions.GetSessionAsync(agent, key));
        Assert.Null(await sessions.GetSessionAsync(federation, key));
        Assert.Null(await sessions.GetSessionAsync(agent, key.WithPartition("tenant", "another")));
        Assert.Null(await sessions.GetSessionAsync(agent, new AgentSessionStoreKey(first.ConversationId).WithPartition("isolation", "other")));
    }

    [Fact]
    public async Task SaveSessionAsync_HistoryGrewDuringInference_PreservesOriginalParentAndSessionPosition()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await using var services = CreateServices(fixture, []);
        var assistant = services.GetRequiredService<AssistantService>();
        var first = await assistant.AskAsync("List my peers");
        var agent = await services.GetRequiredService<IAIAgentFactory>().CreateAsync(AgentKeys.Assistant, services);
        var sessions = services.GetRequiredService<AgentSessionStore>();
        var key = new AgentSessionStoreKey(first.ConversationId).WithPartition("isolation", "owner");
        var session = await sessions.GetSessionAsync(agent, key);
        Assert.NotNull(session);

        await assistant.AskAsync("Another turn", first.ConversationId);
        await agent.RunAsync("Concurrent turn", session);
        await sessions.SaveSessionAsync(agent, key, session);
        await agent.RunAsync("Same session", session);
        await sessions.SaveSessionAsync(agent, key, session);

        await using var db = fixture.CreateDbContext();
        var messages = await db.ConversationMessages.OrderBy(m => m.Sequence).ToListAsync();
        Assert.Equal(["List my peers", "Another turn", "Concurrent turn", "Same session"], messages.Where(m => m.Role == "user").Select(m => m.Text));
        Assert.Equal(messages[3].Id, messages[4].ParentMessageId);
        Assert.Equal(messages[3].Id, messages[6].ParentMessageId);
        Assert.Equal(messages[7].Id, messages[8].ParentMessageId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveSessionAsync_ConcurrentWriters_AppendWholeTurnsAndReplayInCommitOrder(bool existing)
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests);
        var assistant = services.GetRequiredService<AssistantService>();
        if (existing)
        {
            await assistant.AskAsync("Initial turn", "shared");
        }

        var agent = await services.GetRequiredService<IAIAgentFactory>().CreateAsync(AgentKeys.Assistant, services);
        var sessions = services.GetRequiredService<AgentSessionStore>();
        var key = new AgentSessionStoreKey("shared").WithPartition("isolation", "owner");
        var first = await sessions.GetOrCreateSessionAsync(agent, key);
        var second = await sessions.GetOrCreateSessionAsync(agent, key);
        await agent.RunAsync("Question A", first);
        await agent.RunAsync("Question B", second);

        // SQLite executes async commands synchronously, so each writer needs its own thread.
        await Task.WhenAll(Task.Run(async () => await sessions.SaveSessionAsync(agent, key, first)),
            Task.Run(async () => await sessions.SaveSessionAsync(agent, key, second)));

        await using var db = fixture.CreateDbContext();
        var messages = await db.ConversationMessages.OrderBy(m => m.Sequence).ToListAsync();
        Assert.Equal(messages.Count, (await db.Conversations.SingleAsync()).MessageCount);
        Assert.Equal(Enumerable.Range(0, messages.Count), messages.Select(m => m.Sequence));
        var turns = messages.Where(m => m.Role == "user").TakeLast(2).ToArray();
        Assert.Equal(["Question A", "Question B"], turns.Select(m => m.Text).Order());
        Assert.Equal(existing ? messages[3].Id : null, turns[0].ParentMessageId);
        Assert.Equal(turns[0].ParentMessageId, turns[1].ParentMessageId);
        Assert.All(messages.Where(m => m.Role != "user"), m => Assert.Equal(messages[m.Sequence - 1].Id, m.ParentMessageId));

        await assistant.AskAsync("Follow-up", "shared");
        Assert.Matches($"{turns[0].Text}.*{turns[1].Text}.*Follow-up", requests[^1].GetProperty("input").GetRawText());
    }
#pragma warning restore MAAI001

    private static ServiceProvider CreateServices(AppDatabaseFixture fixture, List<JsonElement> requests)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:DataDirectory"] = fixture.DirectoryPath,
            ["Evelyn:Agents:Types:Interactive:Provider"] = "test",
            ["Evelyn:Agents:Types:Interactive:Model"] = "test-model",
            ["Evelyn:Agents:Providers:test:Type"] = "Responses",
            ["Evelyn:Agents:Providers:test:BaseUrl"] = "https://example.invalid",
            ["Evelyn:Agents:Providers:test:Credential:ApiKey"] = "test-key"
        }).Build();
        var services = new ServiceCollection().AddLogging().AddEvelynServices(configuration);
        services.AddHttpClient("agents-test").ConfigurePrimaryHttpMessageHandler(() => new ResponsesHandler(requests));
        return services.BuildServiceProvider();
    }

    private sealed class ResponsesHandler(List<JsonElement> requests) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests.Add(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(cancellationToken)));
            string item = requests.Count == 1
                ? """{"type":"function_call","name":"list_federation_peers","id":"fc_test","call_id":"call_peers","arguments":"{}","status":"completed"}"""
                : """{"type":"message","id":"msg_test","role":"assistant","status":"completed","content":[{"type":"output_text","text":"None","annotations":[]}]}""";
            string json = $$"""{"id":"resp_test","object":"response","created_at":1,"status":"completed","model":"test-model","output":[{{item}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
