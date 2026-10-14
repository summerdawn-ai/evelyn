using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests;

internal sealed class PipelineDatabaseFixture : DatabaseFixtureBase
{
    private PipelineDatabaseFixture(string directoryPath)
        : base(directoryPath)
    {
    }

    public EvelynDerivedDbContext CreateDerivedDbContext()
    {
        var options = new DbContextOptionsBuilder<EvelynDerivedDbContext>()
            .UseSqlite($"Data Source={Path.Combine(DirectoryPath, "derived.db")};Foreign Keys=True;Pooling=False;")
            .Options;
        return new EvelynDerivedDbContext(options);
    }

    public SqliteEvelynRawRepository CreateRawRepository() => new(Path.Combine(DirectoryPath, "raw.db"));

    public static async Task<PipelineDatabaseFixture> CreateAsync()
    {
        string directoryPath = CreateDirectory("evelyn-pipeline-tests");
        Directory.CreateDirectory(directoryPath);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "raw.db"), typeof(SqliteEvelynRawRepository).Namespace!);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "derived.db"), typeof(EvelynDerivedDbContext).Namespace!);
        return new PipelineDatabaseFixture(directoryPath);
    }

    private static async Task CreateDatabaseAsync(string path, string schemaNamespace)
    {
        await ManifestSqlRunner.CreateAsync(path, schemaNamespace);
        await ManifestSqlRunner.MigrateAsync(path, schemaNamespace);
    }
}
