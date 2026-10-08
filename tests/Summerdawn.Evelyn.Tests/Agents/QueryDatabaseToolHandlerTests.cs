using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class QueryDatabaseToolHandlerTests
{
    [Fact]
    public async Task QueryDatabase_SingleQuery_ReturnsRows()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        var args = new AIFunctionArguments { ["query"] = "SELECT 1 AS n" };

        var root = ParseToolResult(await function.InvokeAsync(args));

        Assert.Equal(1, root.GetArrayLength());
        Assert.Equal(1, root[0].GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task QueryDatabase_RequiresSingleQueryArgument()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        var args = new AIFunctionArguments { ["queries"] = new[] { "SELECT 1", "SELECT 2" } };

        await Assert.ThrowsAsync<ArgumentException>(() => function.InvokeAsync(args).AsTask());
    }

    [Theory]
    [InlineData("query_database")]
    [InlineData("query_database_deduplication")]
    [InlineData("query_database_attribution")]
    [InlineData("query_database_federation")]
    public async Task QueryDatabase_Variants_ReturnRows(string toolName)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, toolName);
        var args = new AIFunctionArguments { ["query"] = "SELECT 1 AS n" };

        var root = ParseToolResult(await function.InvokeAsync(args));

        Assert.Equal(1, root.GetArrayLength());
        Assert.Equal(1, root[0].GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task QueryDatabase_InvalidSqlPropagatesToTheFunctionInvocationMiddleware()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        const string query = "SELECT private_column FROM Contact";
        var args = new AIFunctionArguments { ["query"] = query };

        var exception = await Assert.ThrowsAsync<SqliteException>(() => function.InvokeAsync(args).AsTask());

        Assert.Contains("no such column: private_column", exception.Message);
    }

    [Fact]
    public async Task QueryDatabase_DetailedSqlExceptionAllowsChatClientAgentToRetry()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, "query_database_deduplication");
        var innerClient = new QueryRetryChatClient();
        var chatClient = new FunctionInvokingChatClient(innerClient)
        {
            IncludeDetailedErrors = true
        };
        var agent = new ChatClientAgent(chatClient, new ChatClientAgentOptions
        {
            ChatOptions = new ChatOptions { Tools = [function] }
        });

        var response = await agent.RunAsync("Query the database.");

        Assert.Equal("Query completed.", response.Text);
        Assert.Equal(3, innerClient.Requests.Count);
        var errorResult = Assert.Single(innerClient.Requests[1].SelectMany(message => message.Contents).OfType<FunctionResultContent>());
        Assert.Contains("no such column: private_column", errorResult.Result?.ToString());
        var successfulResult = Assert.Single(innerClient.Requests[2].SelectMany(message => message.Contents).OfType<FunctionResultContent>(),
            result => result.CallId == "call-2");
        Assert.Contains("\"n\":1", successfulResult.Result?.ToString());
    }

    [Theory]
    [InlineData("query_database_deduplication")]
    [InlineData("query_database_attribution")]
    public void QueryDatabaseAnonymization_PreservesToolNameAndClearsArguments(string toolName)
    {
        var functionCall = new FunctionCallContent(
            "call-1",
            toolName,
            new Dictionary<string, object?> { ["query"] = "SELECT 1" });

        var anonymized = Assert.IsType<FunctionCallContent>(QueryDatabaseToolHandler.Anonymize(functionCall));

        Assert.Equal(toolName, anonymized.Name);
        Assert.NotNull(anonymized.Arguments);
        Assert.Empty(anonymized.Arguments);
    }

    [Fact]
    public void QueryDatabaseAnonymization_ClearsResultPayload()
    {
        var functionResult = new FunctionResultContent("call-1", new[] { new { value = 1 } });

        var anonymized = Assert.IsType<FunctionResultContent>(QueryDatabaseToolHandler.Anonymize(functionResult));

        Assert.Equal(string.Empty, anonymized.Result);
    }

    private static AIFunction CreateTool(EvelynDerivedDbContext dbContext, string toolName = "query_database")
    {
        string connectionString = dbContext.Database.GetDbConnection().ConnectionString;
        var services = new ServiceCollection()
            .AddDbContextFactory<EvelynDerivedDbContext>(options => options.UseSqlite(connectionString))
            .AddSingleton<ILogger<AIAgentFactory>>(NullLogger<AIAgentFactory>.Instance);

        return AIAgentFactory.Tools[toolName](services.BuildServiceProvider());
    }

    private static JsonElement ParseToolResult(object? result)
    {
        // AIFunction serializes Task<string> return values as a JSON string element; parse the inner JSON.
        string json = ((JsonElement)result!).GetString()!;
        return JsonDocument.Parse(json).RootElement;
    }

    private sealed class QueryRetryChatClient : IChatClient
    {
        public List<ChatMessage[]> Requests { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(messages.ToArray());
            var response = Requests.Count switch
            {
                1 => new ChatMessage(ChatRole.Assistant,
                [
                    new FunctionCallContent("call-1", "query_database_deduplication",
                        new Dictionary<string, object?> { ["query"] = "SELECT private_column FROM Contact" })
                ]),
                2 => new ChatMessage(ChatRole.Assistant,
                [
                    new FunctionCallContent("call-2", "query_database_deduplication",
                        new Dictionary<string, object?> { ["query"] = "SELECT 1 AS n" })
                ]),
                _ => new ChatMessage(ChatRole.Assistant, "Query completed."),
            };

            return Task.FromResult(new ChatResponse(response));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
