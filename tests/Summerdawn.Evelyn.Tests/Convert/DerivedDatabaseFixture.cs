using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Convert;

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

    public async Task SaveContactGraphAsync(params ContactEntity[] contacts)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Contacts.AddRangeAsync(contacts);
        await dbContext.SaveChangesAsync();
    }

    public async Task<List<ContactEntity>> LoadContactsAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Contacts
            .AsNoTracking()
            .OrderBy(contact => contact.Id)
            .ToListAsync();
    }

    public async Task<List<ContactIdentityEntity>> LoadContactIdentitiesAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ContactIdentities
            .AsNoTracking()
            .OrderBy(identity => identity.ContactId)
            .ThenBy(identity => identity.Type)
            .ThenBy(identity => identity.Value)
            .ToListAsync();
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
