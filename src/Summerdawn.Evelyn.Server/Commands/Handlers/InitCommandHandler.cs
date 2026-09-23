using System.Text.Json;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Initializes a local Evelyn data directory.
/// </summary>
internal sealed class InitCommandHandler(ILogger<InitCommandHandler> logger)
{
    private static readonly JsonSerializerOptions SettingsSerializerOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>
    /// Creates missing local runtime files without overwriting existing files.
    /// </summary>
    internal async Task InitializeAsync(string? directory, CancellationToken cancellationToken)
    {
        string dataDirectory = Path.GetFullPath(directory ?? EvelynOptions.DefaultDataDirectory);
        logger.LogDebug("Starting Evelyn initialization in {DataDirectory}.", dataDirectory);
        Directory.CreateDirectory(dataDirectory);

        var createdFiles = new List<string>();
        await CreateDatabaseIfMissingAsync(dataDirectory, "raw.db", "Summerdawn.Evelyn.Database.Raw", createdFiles, cancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "derived.db", "Summerdawn.Evelyn.Database.Derived", createdFiles, cancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "shared.db", "Summerdawn.Evelyn.Database.Shared", createdFiles, cancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "app.db", "Summerdawn.Evelyn.Database.App", createdFiles, cancellationToken);

        string settingsPath = Path.Combine(dataDirectory, "appsettings.json");
        if (await CreateSettingsIfMissingAsync(settingsPath, dataDirectory, cancellationToken))
        {
            createdFiles.Add("appsettings.json");
        }

        if (createdFiles.Count == 0)
        {
            logger.LogInformation("Evelyn is already initialized in {DataDirectory}.", dataDirectory);
        }
        else
        {
            logger.LogInformation("Initialized Evelyn in {DataDirectory} and created {Files}.", dataDirectory, string.Join(", ", createdFiles));
        }

        if (directory is not null)
        {
            logger.LogInformation("Use --settings {SettingsPath} for subsequent commands.", settingsPath);
        }
    }

    private static async Task CreateDatabaseIfMissingAsync(string dataDirectory, string fileName, string resourceNamespace, ICollection<string> createdFiles,
        CancellationToken cancellationToken)
    {
        string path = Path.Combine(dataDirectory, fileName);
        if (!TryCreateEmptyFile(path))
        {
            return;
        }

        await ManifestSqlRunner.CreateAsync(path, resourceNamespace, cancellationToken);
        createdFiles.Add(fileName);
    }

    private static async Task<bool> CreateSettingsIfMissingAsync(string settingsPath, string dataDirectory, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(settingsPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(stream, new { Evelyn = new { DataDirectory = dataDirectory } }, SettingsSerializerOptions, cancellationToken);
            return true;
        }
        catch (IOException) when (File.Exists(settingsPath))
        {
            return false;
        }
    }

    private static bool TryCreateEmptyFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            return false;
        }
    }
}
