using Summerdawn.Evelyn.Database.Graph;

namespace Summerdawn.Evelyn.Database.Tests;

internal sealed class GraphDatabaseFixture : IAsyncDisposable
{
    private readonly string directoryPath;
    private readonly string databasePath;

    private GraphDatabaseFixture(string directoryPath, string databasePath)
    {
        this.directoryPath = directoryPath;
        this.databasePath = databasePath;
    }

    public EvelynGraphDbContext CreateDbContext()
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynGraphDbContext>();
        optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        return new EvelynGraphDbContext(optionsBuilder.Options);
    }

    public async Task InsertContactAsync(string id, string createdUtc, string lastUpdatedUtc, string? lastRollupUtc = null)
    {
        await using var dbContext = CreateDbContext();

        if (lastRollupUtc is null)
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO Contact (
                    Id,
                    DisplayName,
                    GivenName,
                    FamilyName,
                    NeedsEnrichment,
                    LastRollupUtc,
                    SourceMethod,
                    SourceKind,
                    SourceConfidence,
                    SourceEvidence,
                    CreatedUtc,
                    LastUpdatedUtc
                )
                VALUES (
                    {0},
                    'Alice Example',
                    'Alice',
                    'Example',
                    1,
                    NULL,
                    'Deterministic',
                    'MicrosoftContact',
                    1.0,
                    'seed',
                    {1},
                    {2}
                );
                """,
                id,
                createdUtc,
                lastUpdatedUtc);

            return;
        }

        await dbContext.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Contact (
                Id,
                DisplayName,
                GivenName,
                FamilyName,
                NeedsEnrichment,
                LastRollupUtc,
                SourceMethod,
                SourceKind,
                SourceConfidence,
                SourceEvidence,
                CreatedUtc,
                LastUpdatedUtc
            )
            VALUES (
                {0},
                'Alice Example',
                'Alice',
                'Example',
                1,
                {3},
                'Deterministic',
                'MicrosoftContact',
                1.0,
                'seed',
                {1},
                {2}
            );
            """,
            id,
            createdUtc,
            lastUpdatedUtc,
            lastRollupUtc);
    }

    public static async Task<GraphDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-database-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "graph.db");
        Directory.CreateDirectory(directoryPath);

        await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.Graph");
        await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.Graph");

        return new GraphDatabaseFixture(directoryPath, databasePath);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return ValueTask.CompletedTask;
    }
}
