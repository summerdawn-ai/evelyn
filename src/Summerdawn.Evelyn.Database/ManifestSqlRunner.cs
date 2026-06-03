using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Text.Json;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Executes manifest-driven SQLite schema, migration, and ad-hoc query operations.
/// </summary>
internal static class ManifestSqlRunner
{
    private static readonly Assembly ThisAssembly = typeof(ManifestSqlRunner).Assembly;

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    internal static Task CreateAsync(
        SqliteConnection connection,
        string resourceNamespace,
        CancellationToken cancellationToken = default) =>
        ExecuteManifestAsync(connection, resourceNamespace, "schema.json", ignoreAppliedMigrations: false, cancellationToken);

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    internal static Task CreateAsync(
        DatabaseFacade database,
        string databasePath,
        string resourceNamespace,
        CancellationToken cancellationToken = default) =>
        ExecuteWithDatabaseAsync(
            database,
            databasePath,
            (connection, state, ct) => ExecuteManifestAsync(connection, state, "schema.json", ignoreAppliedMigrations: false, ct),
            resourceNamespace,
            cancellationToken);

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    internal static Task MigrateAsync(
        SqliteConnection connection,
        string resourceNamespace,
        CancellationToken cancellationToken = default) =>
        ExecuteManifestAsync(connection, resourceNamespace, "migrations.json", ignoreAppliedMigrations: true, cancellationToken);

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    internal static Task MigrateAsync(
        DatabaseFacade database,
        string databasePath,
        string resourceNamespace,
        CancellationToken cancellationToken = default) =>
        ExecuteWithDatabaseAsync(
            database,
            databasePath,
            (connection, state, ct) => ExecuteManifestAsync(connection, state, "migrations.json", ignoreAppliedMigrations: true, ct),
            resourceNamespace,
            cancellationToken);

    /// <summary>
    /// Executes a read-only SQL query against a SQLite connection.
    /// </summary>
    internal static Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(
        SqliteConnection connection,
        string sql,
        CancellationToken cancellationToken = default)
    {
        EnforceSelectOnly(sql);
        return ReadRowsAsync(connection, sql, cancellationToken);
    }

    /// <summary>
    /// Executes a read-only SQL query against a database facade.
    /// </summary>
    internal static Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(
        DatabaseFacade database,
        string databasePath,
        string sql,
        CancellationToken cancellationToken = default)
    {
        EnforceSelectOnly(sql);
        return ExecuteWithDatabaseAsync(
            database,
            databasePath,
            static (connection, state, ct) => ReadRowsAsync(connection, state, ct),
            sql,
            cancellationToken);
    }

    /// <summary>
    /// Builds the standard Evelyn SQLite connection string for a database file.
    /// </summary>
    internal static string BuildConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";

    /// <summary>
    /// Determines whether a migration exception can be safely ignored.
    /// </summary>
    internal static bool ShouldIgnoreMigrationException(SqliteException exception) =>
        exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Validates that the supplied SQL is read-only.
    /// </summary>
    internal static void EnforceSelectOnly(string sql)
    {
        var trimmed = sql.AsSpan().TrimStart();

        while (trimmed.StartsWith("--", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal))
        {
            if (trimmed.StartsWith("--", StringComparison.Ordinal))
            {
                int newlineIndex = trimmed.IndexOf('\n');
                trimmed = newlineIndex < 0 ? [] : trimmed[(newlineIndex + 1)..].TrimStart();
            }
            else
            {
                int endCommentIndex = trimmed.IndexOf("*/", StringComparison.Ordinal);
                trimmed = endCommentIndex < 0 ? [] : trimmed[(endCommentIndex + 2)..].TrimStart();
            }
        }

        if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Only SELECT statements (and CTEs starting with WITH) are permitted.");
        }
    }

    internal static void EnsureDatabaseDirectoryExists(string databasePath)
    {
        string? directoryPath = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }
    }

    private static async Task ExecuteManifestAsync(
        DbConnection connection,
        string resourceNamespace,
        string manifestFileName,
        bool ignoreAppliedMigrations,
        CancellationToken cancellationToken)
    {
        foreach (string relativePath in LoadManifest(resourceNamespace, manifestFileName))
        {
            string sql = LoadSqlFile(resourceNamespace, relativePath);

            try
            {
                await ExecuteNonQueryAsync(connection, sql, cancellationToken);
            }
            catch (SqliteException ex) when (ignoreAppliedMigrations && ShouldIgnoreMigrationException(ex))
            {
                // The migration was already applied in an existing database; keep migration scripts idempotent.
            }
        }
    }

    private static async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(
        DbConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<IReadOnlyDictionary<string, object?>>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<TResult> ExecuteWithDatabaseAsync<TState, TResult>(
        DatabaseFacade database,
        string databasePath,
        Func<DbConnection, TState, CancellationToken, Task<TResult>> action,
        TState state,
        CancellationToken cancellationToken)
    {
        EnsureDatabaseDirectoryExists(databasePath);

        var connection = database.GetDbConnection();
        bool openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            return await action(connection, state, cancellationToken);
        }
        finally
        {
            if (openedHere)
            {
                await database.CloseConnectionAsync();
            }
        }
    }

    private static async Task ExecuteWithDatabaseAsync<TState>(
        DatabaseFacade database,
        string databasePath,
        Func<DbConnection, TState, CancellationToken, Task> action,
        TState state,
        CancellationToken cancellationToken)
    {
        EnsureDatabaseDirectoryExists(databasePath);

        var connection = database.GetDbConnection();
        bool openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await action(connection, state, cancellationToken);
        }
        finally
        {
            if (openedHere)
            {
                await database.CloseConnectionAsync();
            }
        }
    }

    private static string[] LoadManifest(string resourceNamespace, string manifestFileName)
    {
        string resourceName = $"{resourceNamespace}.{manifestFileName}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");

        return JsonSerializer.Deserialize<string[]>(stream)
            ?? throw new InvalidOperationException($"{manifestFileName} is empty or invalid.");
    }

    private static string LoadSqlFile(string resourceNamespace, string relativePath)
    {
        string resourceName = $"{resourceNamespace}.{relativePath.Replace('/', '.').Replace('\\', '.')}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded SQL resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
