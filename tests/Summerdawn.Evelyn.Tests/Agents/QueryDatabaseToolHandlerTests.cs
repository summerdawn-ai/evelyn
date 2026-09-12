using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class QueryDatabaseToolHandlerTests
{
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
    [InlineData("query_database_pipeline")]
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
    public void QueryDatabaseAnonymization_PreservesToolNameAndClearsArguments()
    {
        var functionCall = new FunctionCallContent(
            "call-1",
            "query_database_pipeline",
            new Dictionary<string, object?> { ["query"] = "SELECT 1" });

        var anonymized = Assert.IsType<FunctionCallContent>(QueryDatabaseToolHandler.Anonymize(functionCall));

        Assert.Equal("query_database_pipeline", anonymized.Name);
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
}
