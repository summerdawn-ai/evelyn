using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Database.Tests;

public sealed class DerivedRunTests
{
    [Fact]
    public async Task SaveChangesAsync_WithOldAttempts_KeepsNewestHundredAndLatestSuccessfulConversionPerResource()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("""
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc) VALUES
                ('other', 'Convert', 'MicrosoftEvent', 'Faulted', json_object(), '2020-01-01', '2020-01-01'),
                ('older', 'Convert', 'MicrosoftEmail', 'Completed', json_object(), '2020-01-02', '2020-01-02'),
                ('latest', 'Convert', 'MicrosoftEmail', 'Completed', json_object(), '2020-01-03', '2020-01-03');
            WITH RECURSIVE attempts(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM attempts WHERE n < 100)
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            SELECT 'failed-' || n, 'Convert', 'MicrosoftEmail', 'Faulted', json_object(), '2020-01-04T00:00:00.0000000Z', '2020-01-04T00:00:00.0000000Z' FROM attempts;
            """);

        // An EF write must sort after an earlier seeded run on the same day.
        var started = new DateTime(2020, 1, 4, 1, 0, 0, DateTimeKind.Utc);
        dbContext.Runs.Add(new RunEntity
        {
            Operation = "Convert",
            Type = "MicrosoftEmail",
            State = "Faulted",
            DetailsJson = "{}",
            CreatedAtUtc = started,
            UpdatedAtUtc = started.AddMinutes(1),
        });
        await dbContext.SaveChangesAsync();

        var ids = await dbContext.Runs.Select(run => run.Id).ToListAsync();
        Assert.Equal(102, ids.Count);
        Assert.Contains("other", ids);
        Assert.Contains("latest", ids);
        Assert.DoesNotContain("older", ids);
        Assert.DoesNotContain("failed-1", ids);
        Assert.Contains("failed-2", ids);
    }

    [Fact]
    public async Task SaveChangesAsync_WithMoreThanHundredRecentRuns_KeepsAllRecentActivity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("""
            WITH RECURSIVE attempts(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM attempts WHERE n < 101)
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            SELECT n, 'Refine', 'ContactEnrichment', 'Completed', json_object(), datetime('now', '-29 days'), datetime('now', '-29 days') FROM attempts;
            """);

        dbContext.Runs.Add(new RunEntity
        {
            Operation = "Refine",
            Type = "ContactEnrichment",
            State = "Completed",
            DetailsJson = "{}",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
        });
        await dbContext.SaveChangesAsync();

        var ids = await dbContext.Runs.Select(run => run.Id).ToListAsync();
        Assert.Equal(102, ids.Count);
    }
}
