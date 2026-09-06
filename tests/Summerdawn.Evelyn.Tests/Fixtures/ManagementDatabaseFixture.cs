using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Management;

namespace Summerdawn.Evelyn.Tests;

internal sealed class ManagementDatabaseFixture : IAsyncDisposable
{
    private readonly string directoryPath;
    private readonly string databasePath;

    private ManagementDatabaseFixture(string directoryPath, string databasePath)
    {
        this.directoryPath = directoryPath;
        this.databasePath = databasePath;
    }

    public EvelynManagementDbContext CreateDbContext()
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynManagementDbContext>();
        optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        return new EvelynManagementDbContext(optionsBuilder.Options);
    }

    public IDbContextFactory<EvelynManagementDbContext> CreateDbContextFactory() =>
        new ServiceCollection()
            .AddDbContextFactory<EvelynManagementDbContext>(options => options.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;"))
            .BuildServiceProvider()
            .GetRequiredService<IDbContextFactory<EvelynManagementDbContext>>();

    public async Task SeedAsync(params object[] entities)
    {
        await using var dbContext = CreateDbContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public static async Task<ManagementDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "management.db");
        Directory.CreateDirectory(directoryPath);

        await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.Management");
        await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.Management");

        return new ManagementDatabaseFixture(directoryPath, databasePath);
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
