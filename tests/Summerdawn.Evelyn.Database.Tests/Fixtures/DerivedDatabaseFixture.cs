using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Database.Tests;

internal sealed class DerivedDatabaseFixture : IAsyncDisposable
{
    private readonly string directoryPath;
    private readonly string databasePath;

    private DerivedDatabaseFixture(string directoryPath, string databasePath)
    {
        this.directoryPath = directoryPath;
        this.databasePath = databasePath;
    }

    public EvelynDerivedDbContext CreateDbContext()
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
        optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        return new EvelynDerivedDbContext(optionsBuilder.Options);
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

    public static async Task<DerivedDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-database-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "derived.db");
        Directory.CreateDirectory(directoryPath);

        await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.Derived");
        await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.Derived");

        return new DerivedDatabaseFixture(directoryPath, databasePath);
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
