using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryExecuteSqlTests
{
    private static AIFunction CreateTool(EvelynDerivedDbContext dbContext)
    {
        string connectionString = dbContext.Database.GetDbConnection().ConnectionString;
        var services = new ServiceCollection()
            .AddDbContextFactory<EvelynDerivedDbContext>(options => options.UseSqlite(connectionString))
            .AddSingleton<ILogger<AIAgentFactory>>(NullLogger<AIAgentFactory>.Instance);

        return AIAgentFactory.Tools["execute_sql"](services.BuildServiceProvider());
    }

    private static JsonElement ParseToolResult(object? result)
    {
        // AIFunction serializes Task<string> return values as a JSON string element; parse the inner JSON.
        string json = ((JsonElement)result!).GetString()!;
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task ExecuteSql_SingleQuery_ReturnsOneResultEntry()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        var args = new AIFunctionArguments { ["queries"] = new[] { "SELECT 1 AS n" } };

        var root = ParseToolResult(await function.InvokeAsync(args));

        Assert.Equal(1, root.GetProperty("results").GetArrayLength());
    }

    [Fact]
    public async Task ExecuteSql_MultipleQueries_ReturnsOneResultEntryPerQuery()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        var args = new AIFunctionArguments
        {
            ["queries"] = new[] { "SELECT 1 AS n", "SELECT 2 AS n", "SELECT 3 AS n" }
        };

        var root = ParseToolResult(await function.InvokeAsync(args));

        Assert.Equal(3, root.GetProperty("results").GetArrayLength());
    }

    [Fact]
    public async Task ExecuteSql_MoreThanFiveQueries_ThrowsArgumentException()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext);
        string[] queries = ["SELECT 1", "SELECT 2", "SELECT 3", "SELECT 4", "SELECT 5", "SELECT 6"];
        var args = new AIFunctionArguments { ["queries"] = queries };

        await Assert.ThrowsAsync<ArgumentException>(() => function.InvokeAsync(args).AsTask());
    }
}
