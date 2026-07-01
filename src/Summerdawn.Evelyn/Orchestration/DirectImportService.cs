using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Dispatches direct provider imports that stream connector pages into the raw database.
/// </summary>
public sealed class DirectImportService(IEvelynRawRepository rawRepository, MicrosoftDirectImportWorker microsoftWorker, LinkedInDirectImportWorker linkedInWorker, ILogger<DirectImportService> logger)
{
    /// <summary>
    /// Runs one direct Microsoft import.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="mode">The direct import mode.</param>
    /// <param name="resumeRunId">The optional run identifier for resume mode.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> ImportMicrosoftAsync(MicrosoftDownloadResource resource, DirectImportMode mode = DirectImportMode.Full, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting direct Microsoft {Mode} import for {Resource}.", mode, resource);

        var runId = await RunAsync(() => microsoftWorker.RunAsync(resource, mode, resumeRunId, fromTimestampUtc, cancellationToken), cancellationToken);
        logger.LogInformation("Finished direct Microsoft {Mode} import for {Resource} run {RunId}.", mode, resource, runId);
        return runId;
    }

    /// <summary>
    /// Runs one direct LinkedIn import.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="mode">The direct import mode.</param>
    /// <param name="resumeRunId">The optional run identifier for resume mode.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> ImportLinkedInAsync(LinkedInDownloadResource resource, DirectImportMode mode = DirectImportMode.Full, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting direct LinkedIn {Mode} import for {Resource}.", mode, resource);

        var runId = await RunAsync(() => linkedInWorker.RunAsync(resource, mode, resumeRunId, fromTimestampUtc, cancellationToken), cancellationToken);
        logger.LogInformation("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}.", mode, resource, runId);
        return runId;
    }

    private async Task<Guid> RunAsync(Func<Task<Guid>> runAsync, CancellationToken cancellationToken)
    {
        await rawRepository.CreateAsync(cancellationToken);
        await rawRepository.MigrateAsync(cancellationToken);
        return await runAsync();
    }
}
