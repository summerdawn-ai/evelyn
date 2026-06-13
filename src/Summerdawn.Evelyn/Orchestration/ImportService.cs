using Summerdawn.Evelyn.Database.Raw;

using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Runs import operations against an Evelyn database.
/// </summary>
public sealed class ImportService(IEvelynRawRepository rawRepository)
{
    /// <summary>
    /// Imports LinkedIn export data.
    /// </summary>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="cancellationToken">Cancels the LinkedIn import.</param>
    public Task ImportLinkedInAsync(string? exportDir = null, CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(exportDir ?? Path.Combine(ImportPaths.DefaultLocalAppDataRoot, "Export"), static (orchestrator, ct) => orchestrator.RunLinkedInAsync(ct), cancellationToken);

    /// <summary>
    /// Imports Microsoft export data.
    /// </summary>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="cancellationToken">Cancels the Microsoft import.</param>
    public Task ImportMicrosoftAsync(string? exportDir = null, CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(exportDir ?? Path.Combine(ImportPaths.DefaultLocalAppDataRoot, "Export"), static (orchestrator, ct) => orchestrator.RunMicrosoftAsync(ct), cancellationToken);

    private async Task ExecuteImportAsync(string exportDir, Func<ImportOrchestrator, CancellationToken, Task> importAction, CancellationToken cancellationToken)
    {
        Console.WriteLine("Database : configured raw repository");
        Console.WriteLine($"Export   : {exportDir}");
        Console.WriteLine();

        Console.Write("Initializing schema... ");
        await rawRepository.CreateAsync(cancellationToken);
        await rawRepository.MigrateAsync(cancellationToken);
        Console.WriteLine("done.\n");

        await importAction(new ImportOrchestrator(rawRepository, exportDir), cancellationToken);
    }
}
