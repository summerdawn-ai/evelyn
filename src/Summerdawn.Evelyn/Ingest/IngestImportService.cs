using Summerdawn.Evelyn.Database;

namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Runs import operations against an Evelyn database.
/// </summary>
public sealed class IngestImportService
{
    /// <summary>
    /// Imports LinkedIn export data.
    /// </summary>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="dbPath">The SQLite database path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task ImportLinkedInAsync(
        string? exportDir = null,
        string? dbPath = null,
        CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(
            dbPath ?? Path.Combine(IngestPaths.DefaultLocalAppDataRoot, "evelyn.db"),
            exportDir ?? Path.Combine(IngestPaths.DefaultLocalAppDataRoot, "Export"),
            static (orchestrator, ct) => orchestrator.RunLinkedInAsync(ct),
            cancellationToken);

    /// <summary>
    /// Imports Microsoft export data.
    /// </summary>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="dbPath">The SQLite database path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public Task ImportMicrosoftAsync(
        string? exportDir = null,
        string? dbPath = null,
        CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(
            dbPath ?? Path.Combine(IngestPaths.DefaultLocalAppDataRoot, "evelyn.db"),
            exportDir ?? Path.Combine(IngestPaths.DefaultLocalAppDataRoot, "Export"),
            static (orchestrator, ct) => orchestrator.RunMicrosoftAsync(ct),
            cancellationToken);

    private static async Task ExecuteImportAsync(
        string dbPath,
        string exportDir,
        Func<ImportOrchestrator, CancellationToken, Task> importAction,
        CancellationToken cancellationToken)
    {
        Console.WriteLine($"Database : {dbPath}");
        Console.WriteLine($"Export   : {exportDir}");
        Console.WriteLine();

        var database = new EvelynDatabase(dbPath);
        Console.Write("Initializing schema... ");
        await database.InitializeAsync(cancellationToken);
        Console.WriteLine("done.\n");

        await importAction(new ImportOrchestrator(database, exportDir), cancellationToken);
    }
}
