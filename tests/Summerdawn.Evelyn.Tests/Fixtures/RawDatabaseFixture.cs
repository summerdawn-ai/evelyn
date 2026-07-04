using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests;

internal sealed class RawDatabaseFixture : IAsyncDisposable
{
    private RawDatabaseFixture(string directoryPath, SqliteEvelynRawRepository repository, SqliteEvelynRawRepositoryForImport importRepository)
    {
        DirectoryPath = directoryPath;
        Repository = repository;
        ImportRepository = importRepository;
    }

    public string DirectoryPath { get; }

    public SqliteEvelynRawRepository Repository { get; }

    public SqliteEvelynRawRepositoryForImport ImportRepository { get; }

    public static async Task<RawDatabaseFixture> CreateAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"evelyn-raw-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var repo = new SqliteEvelynRawRepository(Path.Combine(directory, "raw.db"));
        await ManifestSqlRunner.CreateAsync(Path.Combine(directory, "raw.db"), typeof(SqliteEvelynRawRepository).Namespace!);
        await ManifestSqlRunner.MigrateAsync(Path.Combine(directory, "raw.db"), typeof(SqliteEvelynRawRepository).Namespace!);
        var importRepo = new SqliteEvelynRawRepositoryForImport(Path.Combine(directory, "raw.db"));
        return new RawDatabaseFixture(directory, repo, importRepo);
    }

    public async Task<RunRecord> LoadRunAsync(Guid runId)
    {
        return await Repository.LoadRunAsync(runId) ?? throw new InvalidOperationException($"Run {runId} was not found.");
    }

    public ValueTask DisposeAsync()
    {
        if (Directory.Exists(DirectoryPath))
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }

        return ValueTask.CompletedTask;
    }
}
