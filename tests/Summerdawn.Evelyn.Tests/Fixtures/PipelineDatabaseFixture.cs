using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Graph;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests;

internal sealed class PipelineDatabaseFixture : DatabaseFixtureBase
{
    private PipelineDatabaseFixture(string directoryPath)
        : base(directoryPath)
    {
    }

    public EvelynGraphDbContext CreateGraphDbContext()
    {
        var options = new DbContextOptionsBuilder<EvelynGraphDbContext>()
            .UseSqlite($"Data Source={Path.Combine(DirectoryPath, "graph.db")};Foreign Keys=True;Pooling=False;")
            .Options;
        return new EvelynGraphDbContext(options);
    }

    public SqliteEvelynRawRepository CreateRawRepository() => new(Path.Combine(DirectoryPath, "raw.db"));

    public override ValueTask DisposeAsync()
    {
        // Cleanup reads the graph through a separate read-only pool, which otherwise locks the fixture on Windows.
        using var graph = new SqliteConnection($"Data Source={Path.Combine(DirectoryPath, "graph.db")};Mode=ReadOnly");
        SqliteConnection.ClearPool(graph);
        return base.DisposeAsync();
    }

    public static async Task<PipelineDatabaseFixture> CreateAsync()
    {
        string directoryPath = CreateDirectory("evelyn-pipeline-tests");
        Directory.CreateDirectory(directoryPath);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "raw.db"), typeof(SqliteEvelynRawRepository).Namespace!);
        await CreateDatabaseAsync(Path.Combine(directoryPath, "graph.db"), typeof(EvelynGraphDbContext).Namespace!);
        return new PipelineDatabaseFixture(directoryPath);
    }

    private static async Task CreateDatabaseAsync(string path, string schemaNamespace)
    {
        await ManifestSqlRunner.CreateAsync(path, schemaNamespace);
        await ManifestSqlRunner.MigrateAsync(path, schemaNamespace);
    }
}
