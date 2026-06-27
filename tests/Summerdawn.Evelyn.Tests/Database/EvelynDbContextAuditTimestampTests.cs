using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Database;

public sealed class EvelynDbContextAuditTimestampTests
{
    [Fact]
    public async Task SaveChangesAsync_WithNewTrackedEntity_SetsCreatedAndLastUpdatedUtc()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();

        var contact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            GivenName = "Alice",
            FamilyName = "Example",
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.MicrosoftContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

        await dbContext.Contacts.AddAsync(contact);
        await dbContext.SaveChangesAsync();

        Assert.Equal(DateTimeKind.Utc, contact.CreatedUtc.Kind);
        Assert.Equal(contact.CreatedUtc, contact.LastUpdatedUtc);
    }

    [Fact]
    public async Task SaveChangesAsync_WithModifiedTrackedEntity_PreservesCreatedUtcAndUpdatesLastUpdatedUtc()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.InsertContactAsync("contact-1", "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z");

        await using var dbContext = fixture.CreateDbContext();
        var contact = await dbContext.Contacts.SingleAsync(candidate => candidate.Id == "contact-1");

        contact.Summary = "Updated summary";
        await dbContext.SaveChangesAsync();

        DateTime expectedCreatedUtc = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expectedCreatedUtc, contact.CreatedUtc);
        Assert.NotEqual(expectedCreatedUtc, contact.LastUpdatedUtc);
        Assert.Equal(DateTimeKind.Utc, contact.LastUpdatedUtc.Kind);
    }

    [Fact]
    public async Task Query_WithNullableUtcColumn_MaterializesUtcKind()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.InsertContactAsync("contact-1", "2025-01-01T00:00:00Z", "2025-01-01T00:00:00Z", "2025-01-02T03:04:05Z");

        await using var dbContext = fixture.CreateDbContext();
        var contact = await dbContext.Contacts.SingleAsync(candidate => candidate.Id == "contact-1");

        DateTime expectedLastRollupUtc = new(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        Assert.Equal(expectedLastRollupUtc, contact.LastRollupUtc);
        Assert.Equal(DateTimeKind.Utc, contact.LastRollupUtc?.Kind);
    }

    private sealed class DerivedDatabaseFixture : IAsyncDisposable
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
                        PrimaryCompany,
                        PrimaryTitle,
                        Summary,
                        History,
                        Relationship,
                        RelationshipStrength,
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
                        NULL,
                        NULL,
                        NULL,
                        NULL,
                        NULL,
                        NULL,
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
                    PrimaryCompany,
                    PrimaryTitle,
                    Summary,
                    History,
                    Relationship,
                    RelationshipStrength,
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
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    NULL,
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
            string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
            string databasePath = Path.Combine(directoryPath, "derived.db");
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
            await dbContext.CreateAsync();
            await dbContext.MigrateAsync();
            return new DerivedDatabaseFixture(directoryPath, databasePath);
        }

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
