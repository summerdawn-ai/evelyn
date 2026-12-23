using System.Data;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

public sealed class SqliteEvelynRawRepositoryForImportTests
{
    [Theory]
    [InlineData("Completed")]
    [InlineData("Running")]
    [InlineData("Faulted")]
    public async Task LoadLatestRunAsync_NewerRunsForOtherStatesAndResources_MatchesRequestedImport(string state)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await connection.OpenAsync();
        var now = DateTime.UtcNow;
        var importId = await InsertRunAsync(connection, now.AddDays(-2), state);
        await InsertRunAsync(connection, now.AddDays(-1), state, type: "MicrosoftContact");
        await InsertRunAsync(connection, now, state == "Completed" ? "Faulted" : "Completed");

        var latest = await fixture.ImportRepository.LoadLatestRunAsync("MicrosoftEmail", [state]);

        Assert.NotNull(latest);
        Assert.Equal(importId, latest.Id);
        Assert.Equal("Import", latest.Operation);
        Assert.Equal(state, latest.State);
        Assert.Equal(latest, await fixture.ImportRepository.LoadRunAsync(importId));
        Assert.Equal(latest, await fixture.LoadRunAsync(importId));
        if (state != "Running")
        {
            await Assert.ThrowsAsync<DBConcurrencyException>(() =>
                fixture.ImportRepository.UpdateRunAsync(importId, "Running", detailsJson: "{}", lastErrorResponseJson: null));
        }
    }

    [Fact]
    public async Task CreateRunAsync_RunningImports_InterruptsOnlyMatchingResourceAndRejectsStaleUpdates()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await connection.OpenAsync();
        var old = await InsertRunAsync(connection, DateTime.UtcNow.AddDays(-60), "Running");
        var recent = await InsertRunAsync(connection, DateTime.UtcNow, "Running");
        var other = await InsertRunAsync(connection, DateTime.UtcNow, "Running", "MicrosoftContact");

        var replacement = await fixture.ImportRepository.CreateRunAsync("MicrosoftEmail", "{}");

        Assert.Equal("Running", (await fixture.LoadRunAsync(other)).State);
        Assert.Equal("Running", (await fixture.LoadRunAsync(replacement.Id)).State);
        foreach (var id in new[] { old, recent })
        {
            var run = await fixture.LoadRunAsync(id);
            Assert.Equal("Interrupted", run.State);
            Assert.Equal(replacement.CreatedAtUtc, run.UpdatedAtUtc);
            await Assert.ThrowsAsync<DBConcurrencyException>(() => fixture.ImportRepository.UpdateRunAsync(id, "Completed", "{}", null));
            await Assert.ThrowsAsync<DBConcurrencyException>(() => fixture.ImportRepository.UpdateRunAsync(id, "Faulted", "{}", null));
        }
    }

    [Theory]
    [InlineData(31, 100)]
    [InlineData(29, 102)]
    public async Task CreateRunAsync_HistoryExceedsCountLimit_KeepsNewestHundredAndRecentActivityPerSourceTable(int ageDays, int retained)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await connection.OpenAsync();
        var timestamp = DateTime.UtcNow.AddDays(-ageDays);
        var contactId = await InsertRunAsync(connection, timestamp.AddDays(-2), type: "MicrosoftContact");
        var oldestId = await InsertRunAsync(connection, timestamp);
        await InsertHundredImportsAsync(connection, timestamp.AddHours(1));

        await fixture.ImportRepository.CreateRunAsync("MicrosoftEmail", "{}");

        Assert.Equal(retained + 1, await fixture.Repository.CountAsync("Run"));
        Assert.Equal(ageDays <= 30, await fixture.Repository.LoadRunAsync(oldestId) is not null);
        Assert.NotNull(await fixture.Repository.LoadRunAsync(contactId));
    }

    [Fact]
    public async Task CreateRunAsync_ImportsOutsideBothLimits_ProtectsLiveReferencesRunningImportsAndLatestBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await connection.OpenAsync();
        var start = DateTime.UtcNow.AddDays(-60);
        var referencedId = await InsertRunAsync(connection, start);
        var runningId = await InsertRunAsync(connection, start, "Running");
        var faultedId = await InsertRunAsync(connection, start, "Faulted");
        var checkpointId = await InsertRunAsync(connection, start, updatedAtUtc: start.AddDays(20));
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO MicrosoftEmail (MessageId, RunReference, RawJson) VALUES ('message-1', $reference, '{}')";
        command.Parameters.AddWithValue("$reference", $"RunId={referencedId:D}");
        await command.ExecuteNonQueryAsync();

        await InsertHundredImportsAsync(connection, start.AddDays(10));

        Assert.NotNull(await fixture.ImportRepository.LoadRunAsync(referencedId));
        Assert.NotNull(await fixture.ImportRepository.LoadRunAsync(runningId));
        Assert.Null(await fixture.ImportRepository.LoadRunAsync(faultedId));
        var checkpoint = await fixture.ImportRepository.LoadLatestRunAsync("MicrosoftEmail", ["Completed"]);
        Assert.Equal(checkpointId, checkpoint?.Id);

        // A later import replaces the reference and becomes the new incremental checkpoint.
        await fixture.ImportRepository.UpdateRunAsync(runningId, "Completed", "{}", null);
        command.CommandText = "UPDATE MicrosoftEmail SET RunReference = $reference";
        command.Parameters["$reference"].Value = $"RunId={runningId:D}";
        await command.ExecuteNonQueryAsync();
        await fixture.ImportRepository.CreateRunAsync("MicrosoftEmail", "{}");

        Assert.Null(await fixture.ImportRepository.LoadRunAsync(referencedId));
        Assert.Null(await fixture.ImportRepository.LoadRunAsync(checkpointId));
        Assert.Null(await fixture.ImportRepository.LoadRunAsync(faultedId));
    }

    private static async Task<Guid> InsertRunAsync(SqliteConnection connection, DateTime createdAtUtc, string state = "Completed",
        string type = "MicrosoftEmail", DateTime? updatedAtUtc = null)
    {
        var id = Guid.NewGuid();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ($id, 'Import', $type, $state, '{}', $created, $updated)
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$type", type);
        command.Parameters.AddWithValue("$state", state);
        command.Parameters.AddWithValue("$created", createdAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$updated", (updatedAtUtc ?? createdAtUtc).ToString("O"));
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task InsertHundredImportsAsync(SqliteConnection connection, DateTime timestamp)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            WITH RECURSIVE imports(n) AS (VALUES (1) UNION ALL SELECT n + 1 FROM imports WHERE n < 100)
            INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
            SELECT printf('00000000-0000-4000-8000-%012d', n), 'Import', 'MicrosoftEmail', 'Completed', '{}', $timestamp, $timestamp
            FROM imports
            """;
        command.Parameters.AddWithValue("$timestamp", timestamp.ToString("O"));
        await command.ExecuteNonQueryAsync();
    }
}
