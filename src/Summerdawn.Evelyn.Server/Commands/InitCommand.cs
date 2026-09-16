using System.Text.Json;

using DotMake.CommandLine;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Initializes a local Evelyn data directory.
/// </summary>
[CliCommand(Name = "init", Description = "Initialize Evelyn settings and data.")]
internal sealed class InitCommand
{
    private static readonly JsonSerializerOptions SettingsSerializerOptions = new()
    {
        WriteIndented = true,
    };

    [CliOption(Name = "directory", Description = "Directory in which to create Evelyn data. Defaults to the local application-data directory.")]
    public string? Directory { get; set; }

    /// <summary>
    /// Creates missing local runtime files without overwriting existing files.
    /// </summary>
    public async Task RunAsync(CliContext context)
    {
        using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
        var logger = loggerFactory.CreateLogger<InitCommand>();
        string dataDirectory = Path.GetFullPath(Directory ?? EvelynOptions.DefaultDataDirectory);
        System.IO.Directory.CreateDirectory(dataDirectory);

        var createdFiles = new List<string>();
        await CreateDatabaseIfMissingAsync(dataDirectory, "raw.db", "Summerdawn.Evelyn.Database.Raw", createdFiles, context.CancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "derived.db", "Summerdawn.Evelyn.Database.Derived", createdFiles, context.CancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "shared.db", "Summerdawn.Evelyn.Database.Shared", createdFiles, context.CancellationToken);
        await CreateDatabaseIfMissingAsync(dataDirectory, "app.db", "Summerdawn.Evelyn.Database.App", createdFiles, context.CancellationToken);

        string settingsPath = Path.Combine(dataDirectory, "appsettings.json");
        if (await CreateSettingsIfMissingAsync(settingsPath, dataDirectory, context.CancellationToken))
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

        if (Directory is not null)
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
