using System.Reflection;
using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Executes manifest-driven SQLite schema, migration, and ad-hoc query operations.
/// </summary>
public static class ManifestSqlRunner
{
    private static readonly Assembly ThisAssembly = typeof(ManifestSqlRunner).Assembly;

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    public static Task CreateAsync(string databasePath, string resourceNamespace, CancellationToken cancellationToken = default) =>
        ExecuteManifestAsync(databasePath, resourceNamespace, "schema.json", ignoreAppliedMigrations: false, cancellationToken);

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    public static Task MigrateAsync(string databasePath, string resourceNamespace, CancellationToken cancellationToken = default) =>
        ExecuteManifestAsync(databasePath, resourceNamespace, "migrations.json", ignoreAppliedMigrations: true, cancellationToken);

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    private static bool ShouldIgnoreMigrationException(SqliteException exception) =>
        exception.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase);

    private static async Task ExecuteManifestAsync(string databasePath, string resourceNamespace, string manifestFileName, bool ignoreAppliedMigrations, CancellationToken cancellationToken)
    {
        await using var connection = OpenConnection(databasePath);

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

    private static async Task ExecuteNonQueryAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static SqliteConnection OpenConnection(string databasePath)
    {
        string? directoryPath = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        var connection = new SqliteConnection($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
        connection.Open();
        return connection;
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
