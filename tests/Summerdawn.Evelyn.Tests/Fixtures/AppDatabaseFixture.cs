using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Tests;

internal sealed class AppDatabaseFixture : IAsyncDisposable
{
    private readonly string directoryPath;
    private readonly string databasePath;

    private AppDatabaseFixture(string directoryPath, string databasePath)
    {
        this.directoryPath = directoryPath;
        this.databasePath = databasePath;
    }

    public EvelynAppDbContext CreateDbContext()
    {
        var optionsBuilder = new DbContextOptionsBuilder<EvelynAppDbContext>();
        optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        return new EvelynAppDbContext(optionsBuilder.Options);
    }

    public IDbContextFactory<EvelynAppDbContext> CreateDbContextFactory() =>
        new ServiceCollection()
            .AddDbContextFactory<EvelynAppDbContext>(options => options.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;"))
            .BuildServiceProvider()
            .GetRequiredService<IDbContextFactory<EvelynAppDbContext>>();

    public async Task SeedAsync(params object[] entities)
    {
        await using var dbContext = CreateDbContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public static async Task<AppDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
        string databasePath = Path.Combine(directoryPath, "app.db");
        Directory.CreateDirectory(directoryPath);

        await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.App");
        await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.App");

        return new AppDatabaseFixture(directoryPath, databasePath);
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
