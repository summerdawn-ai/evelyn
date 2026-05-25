using System.Reflection;
using System.Text.Json;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Manages the Evelyn SQLite database, including schema initialization.
/// </summary>
public sealed class EvelynDatabase
{
    private static readonly Assembly ThisAssembly = typeof(EvelynDatabase).Assembly;
    private static readonly string SchemaNamespace = typeof(EvelynDatabase).Namespace!;

    private readonly string connectionString;

    public EvelynDatabase(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        // Foreign Keys must be enabled per-connection; WAL mode persists to the db file after first init.
        connectionString = $"Data Source={databasePath};Foreign Keys=True;";
    }

    /// <summary>
    /// Opens and returns a new connection to the database.
    /// </summary>
    public SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(connectionString);
        conn.Open();
        return conn;
    }

    /// <summary>
    /// Initializes the database schema by executing every SQL file listed in schema.json
    /// in the order they are declared. Idempotent: all tables use CREATE IF NOT EXISTS.
    /// Also runs any pending migrations listed in migrations.json.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        string[] schemaPaths = LoadManifest("schema.json");

        await using var conn = OpenConnection();

        foreach (string relativePath in schemaPaths)
        {
            string sql = LoadSqlFile(relativePath);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        string[] migrationPaths = LoadManifest("migrations.json");

        foreach (string relativePath in migrationPaths)
        {
            string sql = LoadSqlFile(relativePath);
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
                when (ex.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
            {
                // Column already exists — migration was already applied; safe to skip.
            }
        }
    }

    private static string[] LoadManifest(string manifestFileName)
    {
        string resourceName = $"{SchemaNamespace}.{manifestFileName}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");

        return JsonSerializer.Deserialize<string[]>(stream)
            ?? throw new InvalidOperationException($"{manifestFileName} is empty or invalid.");
    }

    private static string LoadSqlFile(string relativePath)
    {
        // Embedded resource names use dots as separators and mirror the folder structure.
        string resourceName = $"{SchemaNamespace}.{relativePath.Replace('/', '.').Replace('\\', '.')}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded SQL resource '{resourceName}' not found.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
