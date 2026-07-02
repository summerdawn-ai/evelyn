using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests;
internal sealed class RawDatabaseFixture : IAsyncDisposable
{
    private RawDatabaseFixture(string directoryPath, SqliteEvelynRawRepository repository, SqliteRawRepositoryForImport importRepository)
    {
        DirectoryPath = directoryPath;
        Repository = repository;
        ImportRepository = importRepository;
    }

    public string DirectoryPath { get; }

    public SqliteEvelynRawRepository Repository { get; }

    public SqliteRawRepositoryForImport ImportRepository { get; }

    public static async Task<RawDatabaseFixture> CreateAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"evelyn-raw-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var repo = new SqliteEvelynRawRepository(Path.Combine(directory, "raw.db"));
        await repo.CreateAsync();
        await repo.MigrateAsync();
        var importRepo = new SqliteRawRepositoryForImport(Path.Combine(directory, "raw.db"));
        return new RawDatabaseFixture(directory, repo, importRepo);
    }

    public async Task<RunRecord> LoadRunAsync(Guid runId)
    {
        await using var connection = Repository.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Id = $id
            """;
        command.Parameters.AddWithValue("$id", runId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());

        return new RunRecord(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            DateTime.ParseAsUtc(reader.GetString(5)),
            DateTime.ParseAsUtc(reader.GetString(6)));
    }

    public async Task<int> CountAsync(string tableName)
    {
        await using var connection = Repository.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {tableName}";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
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