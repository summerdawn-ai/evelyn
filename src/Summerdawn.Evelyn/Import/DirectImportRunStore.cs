using System.Globalization;
using System.Text.Json;

using Microsoft.Data.Sqlite;

using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Provides low-level persistence helpers for direct-import runs stored in the raw database.
/// </summary>
internal static class DirectImportRunStore
{
    internal static async Task<RunRecord> CreateAsync(SqliteConnection connection, string type, string payloadJson, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var run = new RunRecord(Guid.NewGuid(), type, DirectImportRunState.Running.ToString(), payloadJson, null, now, now);

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Run (Id, Type, State, PayloadJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ($id, $type, $state, $payload_json, $last_error_response_json, $created_at_utc, $updated_at_utc)
            """;
        command.Parameters.AddWithValue("$id", run.Id.ToString("D", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$type", run.Type);
        command.Parameters.AddWithValue("$state", run.State);
        command.Parameters.AddWithValue("$payload_json", run.PayloadJson);
        command.Parameters.AddWithValue("$last_error_response_json", DBNull.Value);
        command.Parameters.AddWithValue("$created_at_utc", run.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated_at_utc", run.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);

        return run;
    }

    internal static async Task<RunRecord?> LoadAsync(SqliteConnection connection, Guid runId, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Type, State, PayloadJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Id = $id
            """;
        command.Parameters.AddWithValue("$id", runId.ToString("D", CultureInfo.InvariantCulture));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRun(reader) : null;
    }

    internal static async Task<RunRecord?> LoadLatestAsync(SqliteConnection connection, string type, IReadOnlyList<DirectImportRunState> states, CancellationToken cancellationToken)
    {
        if (states.Count == 0)
        {
            return null;
        }

        using var command = connection.CreateCommand();
        string statePredicate = string.Join(" OR ", states.Select((_, index) => $"State = $state_{index}"));
        command.CommandText = $"""
            SELECT Id, Type, State, PayloadJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
            FROM Run
            WHERE Type = $type
              AND ({statePredicate})
            ORDER BY UpdatedAtUtc DESC
            LIMIT 1
            """;
        command.Parameters.AddWithValue("$type", type);
        for (int i = 0; i < states.Count; i++)
        {
            command.Parameters.AddWithValue($"$state_{i}", states[i].ToString());
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRun(reader) : null;
    }

    internal static async Task UpdateAsync(
        SqliteConnection connection,
        Guid runId,
        DirectImportRunState state,
        string payloadJson,
        string? lastErrorResponseJson,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Run
            SET State = $state,
                PayloadJson = $payload_json,
                LastErrorResponseJson = $last_error_response_json,
                UpdatedAtUtc = $updated_at_utc
            WHERE Id = $id
            """;
        command.Parameters.AddWithValue("$id", runId.ToString("D", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$state", state.ToString());
        command.Parameters.AddWithValue("$payload_json", payloadJson);
        command.Parameters.AddWithValue("$last_error_response_json", lastErrorResponseJson ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$updated_at_utc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    internal static string SerializeError(Exception exception)
    {
        var payload = new
        {
            type = exception.GetType().FullName,
            message = exception.Message,
        };

        return JsonSerializer.Serialize(payload);
    }

    private static RunRecord MapRun(SqliteDataReader reader) =>
        new(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            DateTime.ParseAsUtc(reader.GetString(5)),
            DateTime.ParseAsUtc(reader.GetString(6)));
}
