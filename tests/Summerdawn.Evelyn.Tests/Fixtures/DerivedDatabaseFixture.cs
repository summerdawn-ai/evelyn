using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests;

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

    public async Task SeedAsync(params object[] entities)
    {
        await using var dbContext = CreateDbContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public async Task SaveContactGraphAsync(ContactEntity contact)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Contacts.AddAsync(contact);
        await dbContext.SaveChangesAsync();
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

    public async Task<ContactEntity?> LoadContactAsync(string contactId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Contacts
            .Include(contact => contact.Identities)
            .Include(contact => contact.Attributes)
            .Include(contact => contact.Notes)
            .SingleOrDefaultAsync(contact => contact.Id == contactId);
    }

    public async Task<List<ContactEntity>> LoadContactsAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Contacts.OrderBy(contact => contact.Id).ToListAsync();
    }

    public async Task<ContactIdentityEntity?> LoadContactIdentityAsync(string identityId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ContactIdentities.SingleOrDefaultAsync(identity => identity.Id == identityId);
    }

    public async Task<List<ContactIdentityEntity>> LoadContactIdentitiesAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ContactIdentities
            .OrderBy(identity => identity.ContactId)
            .ThenBy(identity => identity.Type)
            .ThenBy(identity => identity.Value)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ParticipationEntity>> LoadParticipationsAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Participations.OrderBy(participation => participation.InteractionId).ToListAsync();
    }

    public static async Task<DerivedDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "derived.db");
        Directory.CreateDirectory(directoryPath);

        var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
        optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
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
