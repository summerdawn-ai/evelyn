namespace Summerdawn.Evelyn.Database.Tests;

public sealed class DerivedPipelineRunTests
{
    [Fact]
    public async Task RecordPipelineRunAsync_WithOldAttempts_KeepsNewestHundredAndLatestSuccessfulConversionPerResource()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("""
            INSERT INTO PipelineRun (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc) VALUES
                ('other', 'Convert', 'MicrosoftEvent', 'Faulted', json_object(), '2020-01-01', '2020-01-01'),
                ('older', 'Convert', 'MicrosoftEmail', 'Completed', json_object(), '2020-01-02', '2020-01-02'),
                ('latest', 'Convert', 'MicrosoftEmail', 'Completed', json_object(), '2020-01-03', '2020-01-03');
            WITH RECURSIVE attempts(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM attempts WHERE n < 100)
            INSERT INTO PipelineRun (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            SELECT 'failed-' || n, 'Convert', 'MicrosoftEmail', 'Faulted', json_object(), '2020-01-04', '2020-01-04' FROM attempts;
            """);

        await dbContext.RecordPipelineRunAsync("Convert", "MicrosoftEmail", DateTime.UtcNow, "Faulted", "{}");

        var ids = await dbContext.Database.SqlQueryRaw<string>("SELECT Id FROM PipelineRun").ToListAsync();
        Assert.Equal(102, ids.Count);
        Assert.Contains("other", ids);
        Assert.Contains("latest", ids);
        Assert.DoesNotContain("older", ids);
        Assert.DoesNotContain("failed-1", ids);
        Assert.Contains("failed-2", ids);
    }

    [Fact]
    public async Task RecordPipelineRunAsync_WithMoreThanHundredRecentRuns_KeepsAllRecentActivity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("""
            WITH RECURSIVE attempts(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM attempts WHERE n < 101)
            INSERT INTO PipelineRun (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            SELECT n, 'Refine', 'ContactEnrichment', 'Completed', json_object(), datetime('now', '-29 days'), datetime('now', '-29 days') FROM attempts;
            """);

        await dbContext.RecordPipelineRunAsync("Refine", "ContactEnrichment", DateTime.UtcNow, "Completed", "{}");

        var ids = await dbContext.Database.SqlQueryRaw<string>("SELECT Id FROM PipelineRun").ToListAsync();
        Assert.Equal(102, ids.Count);
    }
}
