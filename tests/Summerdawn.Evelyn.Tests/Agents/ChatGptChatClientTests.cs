using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ChatGptChatClientTests
{
    [Fact]
    public async Task GetResponseAsync_LocalToolTurn_ReplaysResultAfterRestart()
    {
        await using var fixture = await CreateFixtureAsync();
        await ManifestSqlRunner.CreateAsync(Path.Combine(fixture.DirectoryPath, "graph.db"), "Summerdawn.Evelyn.Database.Graph");
        var requests = new List<JsonElement>();
        AssistantResult first;
        await using (var services = CreateServices(fixture, requests))
        {
            first = await services.GetRequiredService<AssistantService>().AskAsync("Count contacts");
        }

        Assert.Equal("Zero", first.Answer);
        await using var restarted = CreateServices(fixture, requests);
        await restarted.GetRequiredService<AssistantService>().AskAsync("How many?", first.ConversationId);
        Assert.Equal(3, requests.Count);
        foreach (var request in requests)
        {
            Assert.Equal("low", request.GetProperty("reasoning").GetProperty("effort").GetString());
            Assert.True(request.GetProperty("stream").GetBoolean());
            Assert.False(request.GetProperty("store").GetBoolean());
            Assert.False(request.TryGetProperty("conversation", out _));
            Assert.False(request.TryGetProperty("previous_response_id", out _));
            Assert.Contains(request.GetProperty("input").EnumerateArray(), i => i.TryGetProperty("role", out var role) && role.GetString() == "developer");
            var tools = request.GetProperty("tools")[0];
            Assert.Equal("namespace", tools.GetProperty("type").GetString());
            Assert.Contains(tools.GetProperty("tools").EnumerateArray(), tool => tool.GetProperty("name").GetString() == "query_database");
        }

        foreach (var request in requests.Skip(1))
        {
            var input = request.GetProperty("input").EnumerateArray().ToArray();
            var call = Assert.Single(input, item => item.GetProperty("type").GetString() == "function_call");
            Assert.Equal("call_db", call.GetProperty("call_id").GetString());
            Assert.Equal("evelyn", call.GetProperty("namespace").GetString());
            var output = Assert.Single(input, item => item.GetProperty("type").GetString() == "function_call_output");
            Assert.Equal("call_db", output.GetProperty("call_id").GetString());
            Assert.Contains("\"count\":0", JsonSerializer.Deserialize<string>(output.GetProperty("output").GetString()!));
        }
    }

    [Fact]
    public async Task CreateChatClient_WrongEndpoint_RejectsOnlyTheAffectedProvider()
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "completed", pipeline: "Wrong");
        var factory = services.GetRequiredService<ChatClientFactory>();
        using var assistant = factory.CreateChatClient(AgentType.Assistant, "test-model");
        await assistant.GetResponseAsync("Hello");
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateChatClient(AgentType.Pipeline, "test-model"));
        Assert.Contains("exact Responses endpoint", error.Message);
        Assert.Single(requests);
    }

    [Fact]
    public async Task GetResponseAsync_SavedLoginRemoved_DoesNotReusePreviousToken()
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "completed");
        var factory = services.GetRequiredService<ChatClientFactory>();
        using var client = factory.CreateChatClient(AgentType.Assistant, "test-model");
        await client.GetResponseAsync("First");
        await using var db = fixture.CreateDbContext();
        await db.Credentials.ExecuteDeleteAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync("Second"));
        Assert.Contains("Sign in with ChatGPT", error.Message);
        Assert.Single(requests);
    }

    [Fact]
    public async Task GetResponseAsync_SharedProvider_SendsEachRolesModelWithoutSavedCatalog()
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "completed");
        var factory = services.GetRequiredService<ChatClientFactory>();
        using var assistant = factory.CreateChatClient(AgentType.Assistant, "assistant-model");
        using var pipeline = factory.CreateChatClient(AgentType.Pipeline, "pipeline-model");

        await assistant.GetResponseAsync("Hello");
        await pipeline.GetResponseAsync("Summarize");

        Assert.Equal(["assistant-model", "pipeline-model"], requests.Select(request => request.GetProperty("model").GetString()));
    }

    [Fact]
    public async Task GetResponseAsync_StructuredFormat_UsesJsonSchema()
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "completed");
        var factory = services.GetRequiredService<ChatClientFactory>();
        using var client = factory.CreateChatClient(AgentType.Assistant, "test-model");
        await client.GetResponseAsync("Count", new ChatOptions { ResponseFormat = ChatResponseFormat.ForJsonSchema<CountResult>() });
        Assert.Equal("json_schema", Assert.Single(requests).GetProperty("text").GetProperty("format").GetProperty("type").GetString());
    }

    private sealed record CountResult(int Count);

    [Theory]
    [InlineData("limit", "Retry-After: 60", 21)]
    [InlineData("failed", "limit reached", 1)]
    public async Task GetResponseAsync_UsageLimit_RetriesOnlyHttpFailures(string ending, string detail, int expectedAttempts)
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, ending);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<AssistantService>().AskAsync("Hello"));
        Assert.Contains(detail, error.Message);
        Assert.Equal(expectedAttempts, requests.Count);
    }

    [Fact]
    public async Task GetResponseAsync_TransientNetworkFailure_RetriesSuccessfully()
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "transient");
        var result = await services.GetRequiredService<AssistantService>().AskAsync("Hello");
        Assert.Equal("Zero", result.Answer);
        Assert.Equal(2, requests.Count);
    }

    [Theory]
    [InlineData("interrupted")]
    [InlineData("incomplete")]
    [InlineData("failed")]
    public async Task GetResponseAsync_PartialTextWithoutCompletion_DoesNotSaveTurn(string ending)
    {
        await using var fixture = await CreateFixtureAsync();
        await using var services = CreateServices(fixture, [], ending);
        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<AssistantService>().AskAsync("Hello"));
        await using var db = fixture.CreateDbContext();
        Assert.Empty(await db.ConversationMessages.ToListAsync());
    }

    [Theory]
    [InlineData(AgentKeys.ContactEnrichment)]
    [InlineData(AgentKeys.PrivacyFilter)]
    public async Task CreateAsync_PipelineUsesAssignedChatGptProvider_SendsRequest(string key)
    {
        await using var fixture = await CreateFixtureAsync();
        var requests = new List<JsonElement>();
        await using var services = CreateServices(fixture, requests, "completed");
        var factory = services.GetRequiredService<IAIAgentFactory>();
        var agent = await factory.CreateAsync(key, services);
        await agent.RunAsync("A fictional meeting invitation.");
        Assert.Equal("test-model", Assert.Single(requests).GetProperty("model").GetString());
    }

    private static async Task<AppDatabaseFixture> CreateFixtureAsync()
    {
        var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(new CredentialEntity
        {
            Id = Guid.NewGuid().ToString(),
            Category = CredentialCategory.Provider,
            Key = "PLAN",
            Type = CredentialValueType.ChatGptSession,
            StorageMethod = CredentialStorageMethod.Unencrypted,
            Value = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Client = "client",
                Subject = "owner",
                Tokens = new
                {
                    AccessToken = "test-access",
                    RefreshToken = "test-refresh",
                    Scope = "chatgpt.tokens.use.direct",
                    Expires = DateTimeOffset.UtcNow.AddHours(1)
                }
            })
        });
        return fixture;
    }

    private static ServiceProvider CreateServices(AppDatabaseFixture fixture, List<JsonElement> requests, string? ending = null, string pipeline = "plan")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:DataDirectory"] = fixture.DirectoryPath,
            ["Evelyn:Agents:Types:Assistant:Provider"] = "PLAN",
            ["Evelyn:Agents:Providers:Wrong:Type"] = "Responses",
            ["Evelyn:Agents:Providers:Wrong:BaseUrl"] = "https://example.test/v1/responses",
            ["Evelyn:Agents:Providers:Wrong:Credential:Type"] = "ChatGptLoginCredential",
            ["Evelyn:Agents:Types:Assistant:Model"] = "test-model",
            ["Evelyn:Agents:Types:Assistant:ReasoningEffort"] = "Low",
            ["Evelyn:Agents:Types:Pipeline:Model"] = "test-model",
            ["Evelyn:Agents:Types:Pipeline:Provider"] = pipeline,
            ["Evelyn:Agents:Providers:plan:Type"] = "Responses",
            ["Evelyn:Agents:Providers:plan:BaseUrl"] = "https://api.openai.com/v1/responses",
            ["Evelyn:Agents:Providers:plan:Credential:Type"] = "ChatGptLoginCredential"
        }).Build();
        var services = new ServiceCollection().AddLogging().AddEvelynServices(configuration);
        services.AddSingleton<TimeProvider>(new FastRetryTimeProvider());
        services.AddHttpClient("agents-plan").ConfigurePrimaryHttpMessageHandler(() => new PlanHandler(requests, ending));
        return services.BuildServiceProvider();
    }

    private sealed class PlanHandler(List<JsonElement> requests, string? ending) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("https://api.openai.com/v1/responses", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer test-access", request.Headers.Authorization?.ToString());
            requests.Add(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(cancellationToken)));
            if (ending == "transient")
            {
                if (requests.Count == 1)
                {
                    throw new HttpRequestException("Connection interrupted.");
                }
                ending = "completed";
            }

            if (ending == "limit")
            {
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Headers = { RetryAfter = new(TimeSpan.FromSeconds(60)) },
                    Content = new StringContent("""{"error":{"message":"limit reached","code":"subscription_sharing_usage_limit_exceeded"}}""")
                };
            }

            bool tool = requests.Count == 1 && ending is null;
            string item = tool
                ? """{"type":"function_call","name":"query_database","namespace":"evelyn","id":"fc_test","call_id":"call_db","arguments":"{\"query\":\"SELECT COUNT(*) AS count FROM Contact\"}","status":"completed"}"""
                : """{"type":"message","id":"msg_test","role":"assistant","status":"completed","content":[{"type":"output_text","text":"Zero","annotations":[]}]}""";
            string status = ending ?? "completed";
            string error = ending == "failed" ? """{"message":"limit reached","code":"subscription_sharing_usage_limit_exceeded"}""" : "null";
            string response = $$"""{"error":{{error}},"id":"resp_test","object":"response","created_at":1,"status":"{{status}}","model":"test-model","output":[{{item}}]}""";
            string events = tool
                ? ""
                : Event("""{"type":"response.output_text.delta","output_index":0,"content_index":0,"item_id":"msg_test","delta":"Zero","sequence_number":1}""");
            events += Event($$"""{"type":"response.output_item.done","output_index":0,"sequence_number":2,"item":{{item}}}""");
            if (ending != "interrupted")
            {
                events += Event($$"""{"type":"response.{{status}}","sequence_number":3,"response":{{response}}}""");
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(events, Encoding.UTF8, "text/event-stream") };
        }

        private static string Event(string json) => $"event: {JsonSerializer.Deserialize<JsonElement>(json).GetProperty("type")}\ndata: {json}\n\n";
    }
}
