using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Dispatches direct provider imports that stream connector pages into the raw database.
/// </summary>
public sealed class DirectImportService(MicrosoftDirectImportWorker microsoftWorker, LinkedInDirectImportWorker linkedInWorker, ILogger<DirectImportService> logger)
{
    /// <summary>
    /// Runs one direct Microsoft import.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="mode">The direct import mode.</param>
    /// <param name="resumeRunId">The optional run identifier for resume mode.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="filter">The optional OData filter for full imports.</param>
    /// <param name="select">The optional select clause for full imports.</param>
    /// <param name="startDateTimeUtc">The optional calendar range start for full imports.</param>
    /// <param name="endDateTimeUtc">The optional calendar range end for full imports.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> ImportMicrosoftAsync(MicrosoftDownloadResource resource, DirectImportMode mode = DirectImportMode.Full, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null,
        string? filter = null, string? select = null, DateTime? startDateTimeUtc = null, DateTime? endDateTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting direct Microsoft {Mode} import for {Resource}.", mode, resource);

        var runId = await microsoftWorker.RunAsync(resource, mode, resumeRunId, fromTimestampUtc, filter, select, startDateTimeUtc, endDateTimeUtc,
            cancellationToken);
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

        var runId = await linkedInWorker.RunAsync(resource, mode, resumeRunId, fromTimestampUtc, cancellationToken);
        logger.LogInformation("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}.", mode, resource, runId);
        return runId;
    }
}
