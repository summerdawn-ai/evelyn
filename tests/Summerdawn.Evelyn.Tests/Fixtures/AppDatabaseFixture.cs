using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Tests;

internal sealed class AppDatabaseFixture : DatabaseFixtureBase
{
    private readonly string databasePath;

    private AppDatabaseFixture(string directoryPath, string databasePath)
        : base(directoryPath)
    {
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
        string directoryPath = CreateDirectory("evelyn-tests");
        string databasePath = Path.Combine(directoryPath, "app.db");
        Directory.CreateDirectory(directoryPath);

        await ManifestSqlRunner.CreateAsync(databasePath, "Summerdawn.Evelyn.Database.App");
        await ManifestSqlRunner.MigrateAsync(databasePath, "Summerdawn.Evelyn.Database.App");

        return new AppDatabaseFixture(directoryPath, databasePath);
    }

}
