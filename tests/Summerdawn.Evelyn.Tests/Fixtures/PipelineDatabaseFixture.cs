using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Database.Shared;

namespace Summerdawn.Evelyn.Tests;

internal sealed class PipelineDatabaseFixture : IAsyncDisposable
{
    private readonly string directoryPath;

    private PipelineDatabaseFixture(string directoryPath)
    {
        this.directoryPath = directoryPath;
    }

    public string DirectoryPath => directoryPath;

    public EvelynDerivedDbContext CreateDerivedDbContext()
    {
        var options = new DbContextOptionsBuilder<EvelynDerivedDbContext>()
            .UseSqlite($"Data Source={Path.Combine(directoryPath, "derived.db")};Foreign Keys=True;Pooling=False;")
            .Options;
        return new EvelynDerivedDbContext(options);
    }

    public SqliteEvelynRawRepository CreateRawRepository() => new(Path.Combine(directoryPath, "raw.db"));

    public static async Task<PipelineDatabaseFixture> CreateAsync()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-pipeline-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directoryPath);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "raw.db"), typeof(SqliteEvelynRawRepository).Namespace!);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "derived.db"), typeof(EvelynDerivedDbContext).Namespace!);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "shared.db"), typeof(EvelynSharedDbContext).Namespace!);
        return new PipelineDatabaseFixture(directoryPath);
    }

    public ValueTask DisposeAsync()
    {
        if (Directory.Exists(directoryPath))
        {
            Directory.Delete(directoryPath, recursive: true);
        }

        return ValueTask.CompletedTask;
    }

    private static async Task CreateDatabaseAsync(string path, string schemaNamespace)
    {
        await ManifestSqlRunner.CreateAsync(path, schemaNamespace);
        await ManifestSqlRunner.MigrateAsync(path, schemaNamespace);
    }
}
