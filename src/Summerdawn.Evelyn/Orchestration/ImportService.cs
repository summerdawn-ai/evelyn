using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;

using LinkedInOptions = Summerdawn.Evelyn.Configuration.LinkedInConnectorOptions;
using MicrosoftOptions = Summerdawn.Evelyn.Configuration.MicrosoftConnectorOptions;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Runs import operations against an Evelyn database.
/// </summary>
public sealed class ImportService(IEvelynRawRepository rawRepository, IOptions<MicrosoftOptions> microsoftOptions, IOptions<LinkedInOptions> linkedInOptions)
{
    /// <summary>
    /// Imports LinkedIn export data for one resource.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="runName">The optional run folder name to import.</param>
    /// <param name="cancellationToken">Cancels the LinkedIn import.</param>
    public Task ImportLinkedInAsync(LinkedInDownloadResource resource, string? exportDir = null, string? runName = null, CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(exportDir ?? Path.Combine(ImportPaths.DefaultLocalAppDataRoot, "Export"), static (orchestrator, selectedResource, selectedRunName, ct) => orchestrator.RunLinkedInAsync(selectedResource, selectedRunName, ct), resource, runName, cancellationToken);

    /// <summary>
    /// Imports Microsoft export data for one resource.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="exportDir">The export directory to import from.</param>
    /// <param name="runName">The optional run folder name to import.</param>
    /// <param name="cancellationToken">Cancels the Microsoft import.</param>
    public Task ImportMicrosoftAsync(MicrosoftDownloadResource resource, string? exportDir = null, string? runName = null, CancellationToken cancellationToken = default) =>
        ExecuteImportAsync(exportDir ?? Path.Combine(ImportPaths.DefaultLocalAppDataRoot, "Export"), static (orchestrator, selectedResource, selectedRunName, ct) => orchestrator.RunMicrosoftAsync(selectedResource, selectedRunName, ct), resource, runName, cancellationToken);

    private async Task ExecuteImportAsync<TResource>(string exportDir, Func<ImportOrchestrator, TResource, string?, CancellationToken, Task> importAction, TResource resource, string? runName, CancellationToken cancellationToken)
    {
        Console.WriteLine("Database : configured raw repository");
        Console.WriteLine($"Export   : {exportDir}");
        Console.WriteLine($"Run      : {runName ?? "latest"}");
        Console.WriteLine();

        Console.Write("Initializing schema... ");
        await rawRepository.CreateAsync(cancellationToken);
        await rawRepository.MigrateAsync(cancellationToken);
        Console.WriteLine("done.\n");

        await importAction(new ImportOrchestrator(rawRepository, exportDir, microsoftOptions.Value.UserId, linkedInOptions.Value.UserId), resource, runName, cancellationToken);
    }
}
