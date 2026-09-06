using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryExecuteSqlRestrictedTests
{
    private static readonly ShareProfile CharlieProfile = new("share-1", "Charlie",
        "Charlie may read my contacts, but not my interactions.", ["Contact", "ContactIdentity"]);

    private static AIFunction CreateTool(EvelynDerivedDbContext dbContext, ShareProfile? profile)
    {
        string connectionString = dbContext.Database.GetDbConnection().ConnectionString;
        var services = new ServiceCollection()
            .AddDbContextFactory<EvelynDerivedDbContext>(options => options.UseSqlite(connectionString))
            .AddSingleton<IShareProfileProvider>(new StubShareProfileProvider(profile));

        return AIAgentFactory.Tools["execute_sql_restricted"](services.BuildServiceProvider());
    }

    private static JsonElement ParseToolResult(object? result)
    {
        string json = ((JsonElement)result!).GetString()!;
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task ExecuteSqlRestricted_AllowedTable_ReturnsResults()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, CharlieProfile);
        var args = new AIFunctionArguments { ["queries"] = new[] { "SELECT Id FROM Contact" } };

        var root = ParseToolResult(await function.InvokeAsync(args));

        Assert.Equal(1, root.GetProperty("results").GetArrayLength());
    }

    [Theory]
    [InlineData("SELECT * FROM Interaction")]
    [InlineData("SELECT c.Id FROM Contact c JOIN Interaction i ON i.Id = c.Id")]
    [InlineData("WITH allowed AS (SELECT Id FROM Contact) SELECT * FROM allowed JOIN Participation ON 1 = 1")]
    [InlineData("SELECT name FROM sqlite_master")]
    [InlineData("SELECT * FROM Contact, Interaction")]
    [InlineData("SELECT * FROM Interaction -- Interaction AS (")]
    [InlineData("SELECT * FROM Interaction WHERE 'Interaction AS (' <> ''")]
    [InlineData("SELECT (SELECT count(*) FROM Interaction) AS n FROM Contact")]
    [InlineData("SELECT * FROM InteractionForQuery")]
    public async Task ExecuteSqlRestricted_TableOutsideShare_IsRejectedWithPolicyText(string query)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, CharlieProfile);
        var args = new AIFunctionArguments { ["queries"] = new[] { query } };

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => function.InvokeAsync(args).AsTask());

        Assert.Contains(CharlieProfile.PolicyText, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DELETE FROM Contact")]
    [InlineData("UPDATE Contact SET DisplayName = 'x'")]
    [InlineData("SELECT Id FROM Contact; SELECT * FROM Interaction")]
    public async Task ExecuteSqlRestricted_NonReadOnlyOrMultipleStatements_IsRejected(string query)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, CharlieProfile);
        var args = new AIFunctionArguments { ["queries"] = new[] { query } };

        await Assert.ThrowsAsync<ArgumentException>(() => function.InvokeAsync(args).AsTask());
    }

    [Fact]
    public async Task ExecuteSqlRestricted_WithoutApprovedShare_IsRejected()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var function = CreateTool(dbContext, profile: null);
        var args = new AIFunctionArguments { ["queries"] = new[] { "SELECT Id FROM Contact" } };

        await Assert.ThrowsAsync<InvalidOperationException>(() => function.InvokeAsync(args).AsTask());
    }

    private sealed class StubShareProfileProvider(ShareProfile? profile) : IShareProfileProvider
    {
        public Task<ShareProfile?> GetCurrentProfileAsync(CancellationToken cancellationToken = default) => Task.FromResult(profile);

        public Task<ShareProfile?> GetProfileByApiKeyAsync(string apiKey, CancellationToken cancellationToken = default) => Task.FromResult(profile);
    }
}
